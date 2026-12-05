# Part 2: Code Review & Bonus Design

---

## Sample 1: C# (`OrdersController`)

### Issues Ranked by Severity

#### Critical

1. **SQL Injection in `Search(string customer)`**
   - **Code:** `new SqlCommand("SELECT * FROM Orders WHERE CustomerName = '" + customer + "'", conn)`
   - **Why it matters:** Unsanitized user input is concatenated directly into SQL. An attacker can bypass filtering, exfiltrate arbitrary tables, or execute destructive statements (especially dangerous because the connection authenticates as `sa`).
   - **Fix:** Use parameterized queries (`cmd.Parameters.Add("@customer", SqlDbType.NVarChar, 200).Value = customer`) or EF Core LINQ (`_db.Orders.Where(o => o.CustomerName == customer)`).

2. **Hardcoded `sa` Production Database Credentials**
   - **Code:** `new SqlConnection("Server=prod-sql01;Database=Shop;User Id=sa;Password=P@ssw0rd123;")`
   - **Why it matters:** Commits production superuser (`sa`) credentials to source control, violating least privilege and making credential rotation require a code deploy.
   - **Fix:** Use `IConfiguration` / environment variables / Managed Identity / Key Vault with a least-privilege application DB role, injected via `DbContext` DI.

3. **Swallowed Exception Returning `200 OK` in `Create(Order order)`**
   - **Code:** `catch (Exception) { return Ok(); }`
   - **Why it matters:** Silently discards database outages, constraint violations, and concurrency errors while telling the client the order succeeded—causing silent data loss, broken UX, and zero observability.
   - **Fix:** Remove the blanket `try/catch` (handle exceptions in centralized middleware returning RFC 9457 `ProblemDetails` with `500`), log the failure, and let invalid input return `400 Bad Request`.

#### High

4. **Sync-over-Async Blocking (`.Result` + Synchronous I/O)**
   - **Code:** `HttpClient().GetStringAsync(...).Result`, `conn.Open()`, `cmd.ExecuteReader()`, `_db.SaveChanges()`
   - **Why it matters:** Blocking ASP.NET Core request threads on synchronous I/O and `.Result` causes thread-pool starvation under concurrency and risks deadlocks in synchronization contexts.
   - **Fix:** Make controller actions `async Task<ActionResult<...>>`, use `await` on EF Core (`ToListAsync`, `SaveChangesAsync`) and `HttpClient`, and pass `CancellationToken`.

5. **`HttpClient` Socket Exhaustion & DNS Staleness**
   - **Code:** `new HttpClient().GetStringAsync(...)` inside a `while` loop
   - **Why it matters:** Disposing or abandoning a fresh `HttpClient` per call leaves sockets in `TIME_WAIT` until ephemeral ports are exhausted, and prevents connection pooling and DNS refresh.
   - **Fix:** Inject `IHttpClientFactory` or a typed HTTP client (`ITaxClient`) configured with `AddHttpClient<ITaxClient, TaxClient>()` with timeouts and resilience policies.

6. **N+1 External HTTP Calls in `Search`**
   - **Code:** Calls `https://api.example.com/tax/{order.Id}` sequentially for every row returned by the database.
   - **Why it matters:** If a customer has 500 orders, `Search` performs 500 sequential network roundtrips, creating massive tail latency and amplifying downstream outages.
   - **Fix:** Prefer a batch tax endpoint (`POST /tax/batch` with order IDs) or bounded parallelism (`Parallel.ForEachAsync` / `SemaphoreSlim`) with per-call timeouts, and cache/persist tax values where appropriate.

7. **Unmanaged `IDisposable` Resource Leaks & Manual `new ShopDbContext()`**
   - **Code:** `private readonly ShopDbContext _db = new ShopDbContext();` and undisposed `SqlConnection`, `SqlCommand`, and `SqlDataReader`.
   - **Why it matters:** Leaks database connections (exhausting the ADO.NET pool), prevents EF Core scoped lifetime management, breaks unit testing, and bypasses DI configuration.
   - **Fix:** Inject `ShopDbContext` (or a service) via constructor DI; if using ADO.NET directly, always wrap `SqlConnection`, `SqlCommand`, and `SqlDataReader` in `await using`.

#### Medium

8. **Over-Posting & Missing Input Validation / Correct Status Codes in `Create`**
   - **Code:** `Create(Order order)` binds the EF entity directly and returns `Ok()`.
   - **Why it matters:** Clients can set server-owned fields (`Id`, `CreatedAt`, `Total`, `Tax`), invalid/empty payloads aren't validated cleanly, and `200 OK` omits the created resource location (`201 Created`).
   - **Fix:** Accept a dedicated `CreateOrderRequest` DTO with DataAnnotations/FluentValidation, map explicitly to `Order`, and return `CreatedAtAction` (`201`).

9. **Unsafe DataReader Casts, Culture-Dependent `decimal.Parse`, `SELECT *`, and Unbounded Results**
   - **Code:** `(int)reader["Id"]`, `decimal.Parse(rate)`, `SELECT *`, no pagination or `AsNoTracking()`.
   - **Why it matters:** `SELECT *` fetches unused columns and breaks on schema drift; `(decimal)reader["Total"]` throws on `DBNull`; `decimal.Parse` depends on thread locale (`.` vs `,`); unbounded `Search` can return huge payloads and OOM.
   - **Fix:** Project only required columns (DTO projection), use `AsNoTracking()`, use `decimal.TryParse(rate, NumberStyles.Number, CultureInfo.InvariantCulture, out var tax)`, check `customer` non-empty, and add pagination (`page`, `pageSize`).

10. **Missing Logging & `CancellationToken` Support**
    - **Why it matters:** Cannot abort abandoned requests when clients disconnect, and failures/slow tax calls have no structured diagnostics.
    - **Fix:** Accept `CancellationToken` on all endpoints and inject `ILogger<OrdersController>`.

---

### Rewritten C# Code

```csharp
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Shop.Api.Controllers;

public interface ITaxClient
{
    Task<decimal> GetTaxRateAsync(int orderId, CancellationToken cancellationToken);
}

public sealed class HttpTaxClient(HttpClient httpClient, ILogger<HttpTaxClient> logger) : ITaxClient
{
    public async Task<decimal> GetTaxRateAsync(int orderId, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync($"tax/{orderId}", cancellationToken);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!decimal.TryParse(body.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var tax))
        {
            logger.LogWarning("Tax API returned invalid numeric payload '{Payload}' for order {OrderId}", body, orderId);
            throw new InvalidOperationException($"Invalid tax response for order {orderId}.");
        }

        return tax;
    }
}

public sealed record OrderSearchItemDto(int Id, decimal Total, decimal Tax);

public sealed class CreateOrderRequest
{
    [Required, StringLength(200)]
    public string CustomerName { get; init; } = string.Empty;

    [Range(0.01, 1_000_000)]
    public decimal Total { get; init; }
}

[ApiController]
[Route("api/[controller]")]
public sealed class OrdersController(
    ShopDbContext db,
    ITaxClient taxClient,
    ILogger<OrdersController> logger) : ControllerBase
{
    [HttpGet("search")]
    [ProducesResponseType(typeof(IReadOnlyList<OrderSearchItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<OrderSearchItemDto>>> Search(
        [FromQuery, Required, StringLength(200)] string customer,
        [FromQuery, Range(1, int.MaxValue)] int page = 1,
        [FromQuery, Range(1, 100)] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(customer))
        {
            ModelState.AddModelError(nameof(customer), "Customer name is required.");
            return ValidationProblem(ModelState);
        }

        var normalizedCustomer = customer.Trim();

        var baseOrders = await db.Orders
            .AsNoTracking()
            .Where(o => o.CustomerName == normalizedCustomer)
            .OrderByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new { o.Id, o.Total })
            .ToListAsync(cancellationToken);

        // Bounded concurrency avoids sequential N+1 latency while protecting the downstream tax API.
        // Ideally replace with a bulk endpoint (POST /tax/batch) if supported by the tax service.
        using var throttler = new SemaphoreSlim(initialCount: 5);
        var tasks = baseOrders.Select(async o =>
        {
            await throttler.WaitAsync(cancellationToken);
            try
            {
                var tax = await taxClient.GetTaxRateAsync(o.Id, cancellationToken);
                return new OrderSearchItemDto(o.Id, o.Total, tax);
            }
            finally
            {
                throttler.Release();
            }
        });

        var results = await Task.WhenAll(tasks);
        return Ok(results);
    }

    [HttpPost]
    [ProducesResponseType(typeof(OrderSearchItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OrderSearchItemDto>> Create(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = new Order
        {
            CustomerName = request.CustomerName.Trim(),
            Total = request.Total
        };

        db.Orders.Add(order);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Created order {OrderId} for customer", order.Id);

        var dto = new OrderSearchItemDto(order.Id, order.Total, order.Tax);
        return CreatedAtAction(nameof(Search), new { customer = order.CustomerName }, dto);
    }
}
```

*(Registered in `Program.cs` via `builder.Services.AddDbContext<ShopDbContext>(...)`, `builder.Services.AddHttpClient<ITaxClient, HttpTaxClient>(c => { c.BaseAddress = new Uri(...); c.Timeout = TimeSpan.FromSeconds(5); })`, and centralized `UseExceptionHandler()` returning `ProblemDetails`.)*

---

## Sample 2: SQL Server (20M-Row Report Query)

### Issues Ranked by Severity

#### Critical

1. **`NOT IN (SELECT OrderId FROM Refunds)` NULL Trap & Anti-Join Cost**
   - **Why it matters:** In SQL three-valued logic, if `Refunds.OrderId` is nullable and contains even **one `NULL`**, `o.Id NOT IN (SELECT OrderId FROM Refunds)` evaluates to `UNKNOWN` for every row and silently returns **0 rows**! Even when non-nullable, `NOT IN` often disables optimal anti-semi-join plans compared to `NOT EXISTS`.
   - **Fix:** Replace with `NOT EXISTS (SELECT 1 FROM dbo.Refunds r WHERE r.OrderId = o.Id)`.

#### High

2. **Non-SARGable Predicate `YEAR(o.OrderDate) = 2025`**
   - **Why it matters:** Applying `YEAR()` to the `o.OrderDate` column prevents SQL Server from performing an index seek on `OrderDate`, forcing a scan across 20 million rows.
   - **Fix:** Use a half-open SARGable range: `o.OrderDate >= '2025-01-01' AND o.OrderDate < '2026-01-01'` (safe for `DATE`, `DATETIME`, and `DATETIME2` without missing `2025-12-31 23:59:59.997`).

3. **Leading Wildcard `c.Name LIKE '%' + @name + '%'`**
   - **Why it matters:** A leading `%` disables B-tree index seeks on `Customers.Name`, forcing a full scan of `Customers`. Also, if `@name` contains `%`, `_`, or `[`, they act as unintended wildcards, and if `@name` is `NULL`, `LIKE NULL` returns no rows.
   - **Fix:**
     - If prefix search (`@name + '%'`) meets product needs, drop the leading `%` so an index seek works.
     - If true substring search is required, escape wildcards or use a **SQL Server Full-Text Index** (`CONTAINS(c.Name, @ftQuery)`) or trigram/search index; at minimum, use a narrow covering index on `Customers(Name, Id)` so SQL Server scans a compact index rather than the clustered table.

4. **`SELECT *` and Missing Pagination on a 20M-Row Table**
   - **Why it matters:** `SELECT *` returns every column from both `Orders` and `Customers` (including wide text/audit columns and duplicate `Id` columns), prevents covering indexes (forcing millions of key lookups), and saturates network/app memory when hundreds of thousands of rows match without `OFFSET ... FETCH` or keyset pagination.
   - **Fix:** Select only the explicit report columns needed and paginate the report (`OFFSET ... FETCH` or keyset pagination on `(OrderDate, Id)`).

#### Medium

5. **Legacy ANSI-89 Comma Join (`FROM Orders o, Customers c`)**
   - **Why it matters:** Implicit joins mix join conditions with filter predicates in `WHERE`, making accidental `CROSS JOIN` bugs easy during maintenance.
   - **Fix:** Use explicit `INNER JOIN dbo.Customers c ON c.Id = o.CustomerId`.

6. **Unqualified Object Names (`Orders`, `Customers`, `Refunds`)**
   - **Why it matters:** Omitting the `dbo.` schema forces schema resolution per caller and can prevent execution plan reuse across default schemas.
   - **Fix:** Qualify tables with `dbo.Orders`, `dbo.Customers`, `dbo.Refunds`.

---

### Rewritten Query

```sql
DECLARE @StartDate datetime2(0) = '2025-01-01T00:00:00';
DECLARE @EndDate   datetime2(0) = '2026-01-01T00:00:00';

-- Escape LIKE metacharacters if substring search is required
DECLARE @SafeName nvarchar(200) =
    REPLACE(REPLACE(REPLACE(REPLACE(@name, N'\', N'\\'), N'%', N'\%'), N'_', N'\_'), N'[', N'\[');

SELECT
    o.Id            AS OrderId,
    o.OrderDate,
    o.Total,
    c.Id            AS CustomerId,
    c.Name          AS CustomerName
FROM dbo.Orders AS o
INNER JOIN dbo.Customers AS c
    ON c.Id = o.CustomerId
WHERE o.OrderDate >= @StartDate
  AND o.OrderDate <  @EndDate
  AND (@name IS NULL OR @name = N'' OR c.Name LIKE N'%' + @SafeName + N'%' ESCAPE N'\')
  AND NOT EXISTS (
      SELECT 1
      FROM dbo.Refunds AS r
      WHERE r.OrderId = o.Id
  )
ORDER BY o.OrderDate DESC, o.Id DESC
OFFSET (@PageNumber - 1) * @PageSize ROWS
FETCH NEXT @PageSize ROWS ONLY;
```

*(Note: For deep pages on 20M rows, keyset pagination `WHERE (o.OrderDate < @LastOrderDate OR (o.OrderDate = @LastOrderDate AND o.Id < @LastOrderId))` with `TOP (@PageSize)` outperforms `OFFSET/FETCH` by avoiding scanning skipped rows.)*

### Indexes to Consider

1. **Covering / Range Index on `dbo.Orders` (primary driver when `@name` is broad):**
   ```sql
   CREATE NONCLUSTERED INDEX IX_Orders_OrderDate_Desc_Covering
   ON dbo.Orders (OrderDate DESC, Id DESC)
   INCLUDE (CustomerId, Total);
   ```
   Enables an ordered index seek on `[2025-01-01, 2026-01-01)` already sorted by `OrderDate DESC, Id DESC` (eliminating a costly `Sort` operator and clustered key lookups). If 2025 is heavily queried, a filtered index (`WHERE OrderDate >= '2025-01-01' AND OrderDate < '2026-01-01'`) keeps the index smaller.

2. **Alternative Composite Index on `dbo.Orders` (when `@name` is highly selective):**
   ```sql
   CREATE NONCLUSTERED INDEX IX_Orders_CustomerId_OrderDate
   ON dbo.Orders (CustomerId, OrderDate DESC)
   INCLUDE (Total);
   ```
   When `@name` matches only a handful of customers, SQL Server can seek `Customers` first and then seek `Orders` per matching `CustomerId` within the 2025 date range.

3. **Covering / Full-Text Index on `dbo.Customers`:**
   ```sql
   CREATE NONCLUSTERED INDEX IX_Customers_Name
   ON dbo.Customers (Name)
   INCLUDE (Id);
   ```
   Supports prefix searches (`@name + '%'`) via index seek and minimizes I/O for wildcard scans; if arbitrary substring/word search is a core requirement, add a **Full-Text Index** on `dbo.Customers(Name)` and query with `CONTAINS`.

4. **Index on `dbo.Refunds` for Anti-Semi-Join:**
   ```sql
   CREATE NONCLUSTERED INDEX IX_Refunds_OrderId
   ON dbo.Refunds (OrderId);
   ```
   Allows `NOT EXISTS` to perform a fast index seek (or merge anti-semi-join) instead of scanning `Refunds`.

---

## Bonus: AI/LLM Integration Design (8–10 Lines)

1. Run the LLM call on the **ASP.NET Core backend** (never from React) via a dedicated `ITicketSuggestionService` endpoint (`POST /api/tickets/suggest`) or async background worker so API keys stay secret and requests are rate-limited.
2. Use a strict **system prompt** that defines the output JSON schema (`{"suggested_priority":"low|medium|high","summary":"..."}`), instructs the model to summarize in 1–2 neutral sentences, and isolates user `title`/`description` inside delimited tags treated strictly as untrusted data to mitigate prompt injection.
3. Enforce a **3–5 second `HttpClient` timeout**, bounded retries (1 transient retry with jitter), and a graceful fallback (`priority: "medium"`, empty summary) so ticket creation never fails or blocks if the LLM API is slow or unavailable.
4. Control **cost and latency** by selecting a fast, low-cost model, capping input length (e.g., first 1,500 chars) and `max_tokens` (~120), enabling structured JSON mode, and caching identical inputs or running enrichment asynchronously after `201 Created`.
5. Protect **customer data** by redacting PII (emails, phone numbers, credit card patterns, bearer tokens) via regex/NER scrubbing before sending text, sending only `title` and scrubbed `description` (never user IDs/metadata), and using an enterprise/zero-data-retention LLM endpoint with training opt-out enabled.
