-- Least-Privilege SQL Server Runtime Account Setup
-- Run as a DBA/migration principal when provisioning the production database.
-- Runtime connections should NEVER use `sa` or `db_owner`; migrations run separately under a deployment account.

USE [TicketTrackerDb];
GO

-- Replace password before executing in production or retrieve from Secret Manager / Azure Key Vault.
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'ticket_tracker_app_login')
BEGIN
    CREATE LOGIN [ticket_tracker_app_login]
    WITH PASSWORD = N'$(APP_DB_PASSWORD)',
         CHECK_POLICY = ON,
         CHECK_EXPIRATION = OFF;
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'ticket_tracker_app')
BEGIN
    CREATE USER [ticket_tracker_app] FOR LOGIN [ticket_tracker_app_login];
END;
GO

-- Grant minimum DML permissions on application tables only (no DDL, no db_owner, no sysadmin).
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.Tickets            TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.RefreshTokens      TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetUsers        TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetRoles        TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetUserRoles    TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetUserClaims   TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetUserLogins   TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetUserTokens   TO [ticket_tracker_app];
GRANT SELECT, INSERT, UPDATE, DELETE ON OBJECT::dbo.AspNetRoleClaims   TO [ticket_tracker_app];
GO
