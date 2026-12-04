BEGIN TRANSACTION;
DROP INDEX [IX_SaiLechBanGiao_MaLenhChuyen] ON [SaiLechBanGiao];

ALTER TABLE [LenhChuyenKho] DROP CONSTRAINT [CK_LenhChuyenKho_SoKien];

ALTER TABLE [SaiLechBanGiao] ADD [GiaiDoan] nvarchar(30) NOT NULL DEFAULT N'Bàn giao';

ALTER TABLE [LenhChuyenKho] ADD [SoKienNhapKhoThucTe] int NULL;

CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen] ON [SaiLechBanGiao] ([MaLenhChuyen]) WHERE [TrangThai] = N'Chờ xử lý';

CREATE UNIQUE INDEX [IX_SaiLechBanGiao_MaLenhChuyen_GiaiDoan] ON [SaiLechBanGiao] ([MaLenhChuyen], [GiaiDoan]);

ALTER TABLE [SaiLechBanGiao] ADD CONSTRAINT [CK_SaiLechBanGiao_GiaiDoan] CHECK ([GiaiDoan] IN (N'Nhận vận chuyển', N'Bàn giao', N'Nhập kho đích'));

ALTER TABLE [LenhChuyenKho] ADD CONSTRAINT [CK_LenhChuyenKho_SoKien] CHECK (([SoKienXuat] IS NULL OR [SoKienXuat] > 0) AND ([SoKienShipperNhan] IS NULL OR [SoKienShipperNhan] >= 0) AND ([SoKienBanGiaoThucTe] IS NULL OR [SoKienBanGiaoThucTe] >= 0) AND ([SoKienNhapKhoThucTe] IS NULL OR [SoKienNhapKhoThucTe] >= 0));

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261203092534_AddTransferStageDiscrepancies', N'10.0.8');

COMMIT;
GO

