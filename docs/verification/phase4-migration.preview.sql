BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    ALTER TABLE [ThanhToan] ADD [CodCollected] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    ALTER TABLE [ThanhToan] ADD [CodExpected] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    ALTER TABLE [ThanhToan] ADD [CodJourneyId] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    ALTER TABLE [ThanhToan] ADD [CodRevision] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    ALTER TABLE [ThanhToan] ADD [RowVersion] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE TABLE [ChungTuCOD] (
        [Id] nvarchar(20) NOT NULL,
        [RequestId] uniqueidentifier NOT NULL,
        [Fingerprint] nvarchar(64) NOT NULL,
        [Kind] nvarchar(20) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        [ConfirmedBy] nvarchar(20) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ConfirmedAt] datetime2 NULL,
        [Note] nvarchar(500) NOT NULL,
        [Responsible] nvarchar(255) NULL,
        [Plan] nvarchar(500) NULL,
        [Proof] nvarchar(255) NULL,
        [AllowShiftClose] bit NOT NULL,
        [RowVersion] rowversion NOT NULL,
        CONSTRAINT [PK_ChungTuCOD] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ChungTuCOD_NhanVien_ConfirmedBy] FOREIGN KEY ([ConfirmedBy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ChungTuCOD_NhanVien_CreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [NhanVien] ([MaNhanVien]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE TABLE [PhanBoCOD] (
        [Id] int NOT NULL IDENTITY,
        [DocumentId] nvarchar(20) NOT NULL,
        [PaymentId] nvarchar(20) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Actual] decimal(18,2) NULL,
        [Revision] int NOT NULL,
        CONSTRAINT [PK_PhanBoCOD] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PhanBoCOD_ChungTuCOD_DocumentId] FOREIGN KEY ([DocumentId]) REFERENCES [ChungTuCOD] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PhanBoCOD_ThanhToan_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [ThanhToan] ([MaThanhToan]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE INDEX [IX_ThanhToan_CodJourneyId] ON [ThanhToan] ([CodJourneyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE INDEX [IX_ChungTuCOD_ConfirmedBy] ON [ChungTuCOD] ([ConfirmedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE INDEX [IX_ChungTuCOD_CreatedBy] ON [ChungTuCOD] ([CreatedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ChungTuCOD_RequestId] ON [ChungTuCOD] ([RequestId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PhanBoCOD_DocumentId_PaymentId] ON [PhanBoCOD] ([DocumentId], [PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    CREATE INDEX [IX_PhanBoCOD_PaymentId] ON [PhanBoCOD] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    ALTER TABLE [ThanhToan] ADD CONSTRAINT [FK_ThanhToan_HanhTrinhDonHang_CodJourneyId] FOREIGN KEY ([CodJourneyId]) REFERENCES [HanhTrinhDonHang] ([MaHanhTrinh]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210035421_CompleteCodFinancialLedger'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210035421_CompleteCodFinancialLedger', N'10.0.8');
END;

COMMIT;
GO

