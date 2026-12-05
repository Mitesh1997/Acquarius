using Microsoft.AspNetCore.Mvc.ModelBinding;
using TicketTracker.Api.Domain;

namespace TicketTracker.Api.Serialization;

public sealed class SnakeCaseEnumModelBinder<TEnum> : IModelBinder
    where TEnum : struct, Enum
{
    private readonly Func<string?, (bool Success, TEnum Value)> _parser;
    private readonly string _allowedValues;

    public SnakeCaseEnumModelBinder(
        Func<string?, (bool Success, TEnum Value)> parser,
        string allowedValues)
    {
        _parser = parser;
        _allowedValues = allowedValues;
    }

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var valueProviderResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueProviderResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueProviderResult);
        var rawValue = valueProviderResult.FirstValue;

        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return Task.CompletedTask;
        }

        var (success, parsed) = _parser(rawValue);
        if (!success)
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName,
                $"Invalid value '{rawValue}'. Allowed values: {_allowedValues}.");
            return Task.CompletedTask;
        }

        bindingContext.Result = ModelBindingResult.Success(parsed);
        return Task.CompletedTask;
    }
}

public sealed class SnakeCaseEnumModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var targetType = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;

        if (targetType == typeof(TicketStatus))
        {
            return new SnakeCaseEnumModelBinder<TicketStatus>(
                v => (TicketEnumExtensions.TryParseStatus(v, out var s), s),
                "open, in_progress, closed");
        }

        if (targetType == typeof(TicketPriority))
        {
            return new SnakeCaseEnumModelBinder<TicketPriority>(
                v => (TicketEnumExtensions.TryParsePriority(v, out var p), p),
                "low, medium, high");
        }

        return null;
    }
}
