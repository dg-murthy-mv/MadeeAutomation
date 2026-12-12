/* =====================================================================
   MadeeAutomation - 017_Privacy_DataDeletion.sql
   Run AFTER 016. Safe to run more than once.

   Privacy (what madeevision.com/Home/Privacy and /Home/DataDeletion promise):
     ClientConfigs       - CancelledAtUtc   (when the client was set to Cancelled; customer data is
                                             deleted 30 days later)
                         - DataDeletedAtUtc (when that deletion ran)
     DataDeletionRecords - proof of every deletion: when, by whom, what (counts only), why.
                           It holds NO customer details (the customer appears masked).

   Clients that are ALREADY Cancelled get CancelledAtUtc = now, so their customer data is deleted
   30 days after you run this script (MadeeVision gets a reminder email 7 days before).
   To keep one, set it back to Trial or Active in Admin before then.

   HOW TO RUN: as is first (@Commit = 0 = dry run), then with @Commit = 1.
   ===================================================================== */

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Commit bit = 0;   -- 0 = dry run (roll back), 1 = keep changes

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID('dbo.ReviewClicks', 'U') IS NULL
    BEGIN
        ;THROW 50017, 'Run 016_Reviews.sql first.', 1;
    END

    -- ---- The cancellation clock on each client ----
    IF COL_LENGTH('dbo.ClientConfigs', 'CancelledAtUtc') IS NULL
    BEGIN
        EXEC(N'ALTER TABLE dbo.ClientConfigs ADD
                   CancelledAtUtc datetime2 NULL,
                   DataDeletedAtUtc datetime2 NULL;');
        PRINT 'Added CancelledAtUtc / DataDeletedAtUtc to ClientConfigs';

        -- Status 4 = Cancelled. Their 30 days start today.
        EXEC(N'UPDATE dbo.ClientConfigs SET CancelledAtUtc = SYSUTCDATETIME() WHERE Status = 4 AND CancelledAtUtc IS NULL;');
        PRINT 'Started the 30-day clock for clients that were already Cancelled';
    END

    -- ---- Proof of deletions ----
    IF OBJECT_ID('dbo.DataDeletionRecords', 'U') IS NULL
    BEGIN
        EXEC(N'CREATE TABLE dbo.DataDeletionRecords (
            Id uniqueidentifier NOT NULL CONSTRAINT PK_DataDeletionRecords PRIMARY KEY,
            ClientConfigId uniqueidentifier NOT NULL CONSTRAINT FK_DataDeletionRecords_ClientConfigs REFERENCES dbo.ClientConfigs(Id) ON DELETE CASCADE,
            Kind nvarchar(20) NOT NULL,
            Subject nvarchar(200) NOT NULL,
            Summary nvarchar(500) NOT NULL,
            Note nvarchar(300) NULL,
            DeletedBy nvarchar(256) NOT NULL,
            DeletedAtUtc datetime2 NOT NULL);
            CREATE INDEX IX_DataDeletionRecords_ClientConfigId_DeletedAtUtc ON dbo.DataDeletionRecords (ClientConfigId, DeletedAtUtc);');
        PRINT 'Created DataDeletionRecords';
    END

    -- ---- Faster lookups by customer for privacy requests ----
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InboundEvents_ClientConfigId_CustomerId' AND object_id = OBJECT_ID('dbo.InboundEvents'))
    BEGIN
        EXEC(N'CREATE INDEX IX_InboundEvents_ClientConfigId_CustomerId ON dbo.InboundEvents (ClientConfigId, CustomerId);');
        PRINT 'Added index IX_InboundEvents_ClientConfigId_CustomerId';
    END

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ExecutionLogs_ClientConfigId_CustomerId' AND object_id = OBJECT_ID('dbo.ExecutionLogs'))
    BEGIN
        EXEC(N'CREATE INDEX IX_ExecutionLogs_ClientConfigId_CustomerId ON dbo.ExecutionLogs (ClientConfigId, CustomerId);');
        PRINT 'Added index IX_ExecutionLogs_ClientConfigId_CustomerId';
    END

    IF @Commit = 1
    BEGIN
        COMMIT TRANSACTION;
        PRINT '=== COMMITTED ===';
    END
    ELSE
    BEGIN
        ROLLBACK TRANSACTION;
        PRINT '=== DRY RUN - rolled back. Set @Commit = 1 to keep the changes. ===';
    END
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    PRINT '=== FAILED - nothing was changed ===';
    THROW;
END CATCH;
