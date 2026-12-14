"""Build review artifacts from EF CLI output and offline Designer metadata; never connects to SQL."""
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
DOC = ROOT / "docs/verification"
ORIGINALS = {
    "somee-22-to-26.preview.sql": "640a7d8b646b6c6f84d3fe5510df4d02fe4045f9f6fd49d91dfb97dba0891e61",
    "somee-preflight.readonly.sql": "68813b45e870436dbc8cd7abe12bd2a5cd1ee2a750899b626ccac1bd2efa6e9a",
}


def literal(value):
    return "N'" + str(value).replace("'", "''") + "'"


def normalize(value):
    return "".join(part if i % 2 else re.sub(r"[\s()\[\]]", "", part).lower()
                   for i, part in enumerate(re.split(r"('(?:''|[^'])*')", value or "")))


CATALOG = """
DECLARE @Actual TABLE (Kind nvarchar(10), TableName nvarchar(260), ObjectName nvarchar(128), Definition nvarchar(max) COLLATE Latin1_General_100_BIN2);
INSERT @Actual
SELECT N'TABLE',s.name+N'.'+t.name,N'',N'' FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
WHERE t.is_ms_shipped=0 AND t.name<>N'__EFMigrationsHistory'
UNION ALL
SELECT N'COLUMN',s.name+N'.'+t.name,c.name,
    CASE WHEN ty.name IN (N'nvarchar',N'nchar') THEN ty.name+N'('+CASE WHEN c.max_length=-1 THEN N'max' ELSE CONVERT(nvarchar(10),c.max_length/2) END+N')'
         WHEN ty.name IN (N'varchar',N'char',N'varbinary',N'binary') THEN ty.name+N'('+CASE WHEN c.max_length=-1 THEN N'max' ELSE CONVERT(nvarchar(10),c.max_length) END+N')'
         WHEN ty.name IN (N'decimal',N'numeric') THEN ty.name+N'('+CONVERT(nvarchar(10),c.precision)+N','+CONVERT(nvarchar(10),c.scale)+N')'
         WHEN ty.name IN (N'datetime2',N'datetimeoffset',N'time') AND c.scale<>7 THEN ty.name+N'('+CONVERT(nvarchar(10),c.scale)+N')'
         WHEN ty.name=N'timestamp' THEN N'rowversion' ELSE ty.name END
    +N'|'+CONVERT(nvarchar(1),c.is_nullable)+N'|'+CONVERT(nvarchar(1),c.is_identity)
    +CASE WHEN c.is_identity=1 THEN N'|'+CONVERT(nvarchar(30),ic.seed_value)+N','+CONVERT(nvarchar(30),ic.increment_value) ELSE N'' END
    +CASE WHEN c.is_computed=1 THEN N'|UNEXPECTED_COMPUTED' ELSE N'' END
FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.columns c ON c.object_id=t.object_id
JOIN sys.types ty ON ty.user_type_id=c.user_type_id LEFT JOIN sys.identity_columns ic ON ic.object_id=c.object_id AND ic.column_id=c.column_id
WHERE t.is_ms_shipped=0 AND t.name<>N'__EFMigrationsHistory'
UNION ALL
SELECT k.type,s.name+N'.'+t.name,k.name,
 (SELECT STRING_AGG(CONVERT(nvarchar(max),c.name+CASE WHEN ix.is_descending_key=1 THEN N' DESC' ELSE N'' END),N',') WITHIN GROUP(ORDER BY ix.key_ordinal)
 FROM sys.index_columns ix JOIN sys.columns c ON c.object_id=ix.object_id AND c.column_id=ix.column_id
 WHERE ix.object_id=k.parent_object_id AND ix.index_id=k.unique_index_id AND ix.key_ordinal>0)
FROM sys.key_constraints k JOIN sys.tables t ON t.object_id=k.parent_object_id JOIN sys.schemas s ON s.schema_id=t.schema_id
WHERE t.is_ms_shipped=0 AND t.name<>N'__EFMigrationsHistory'
UNION ALL
SELECT N'INDEX',s.name+N'.'+t.name,i.name,CONVERT(nvarchar(1),i.is_unique)+N'|'+ISNULL(i.filter_definition,N'')+N'|'
 +(SELECT STRING_AGG(CONVERT(nvarchar(max),c.name+CASE WHEN ix.is_descending_key=1 THEN N' DESC' ELSE N'' END),N',') WITHIN GROUP(ORDER BY ix.key_ordinal)
 FROM sys.index_columns ix JOIN sys.columns c ON c.object_id=ix.object_id AND c.column_id=ix.column_id
 WHERE ix.object_id=i.object_id AND ix.index_id=i.index_id AND ix.key_ordinal>0)
 +CASE WHEN i.is_disabled=1 OR i.is_hypothetical=1 OR i.type<>2 OR EXISTS
 (SELECT 1 FROM sys.index_columns x WHERE x.object_id=i.object_id AND x.index_id=i.index_id AND x.is_included_column=1) THEN N'|UNEXPECTED_INDEX_OPTIONS' ELSE N'' END
FROM sys.indexes i JOIN sys.tables t ON t.object_id=i.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id
WHERE i.index_id>0 AND i.is_primary_key=0 AND i.is_unique_constraint=0 AND t.is_ms_shipped=0 AND t.name<>N'__EFMigrationsHistory'
UNION ALL
SELECT N'FK',s.name+N'.'+t.name,f.name,
 (SELECT STRING_AGG(CONVERT(nvarchar(max),c.name),N',') WITHIN GROUP(ORDER BY fc.constraint_column_id)
 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=f.object_id)
 +N'|'+rs.name+N'.'+rt.name+N'|'
 +(SELECT STRING_AGG(CONVERT(nvarchar(max),c.name),N',') WITHIN GROUP(ORDER BY fc.constraint_column_id)
 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.referenced_object_id AND c.column_id=fc.referenced_column_id WHERE fc.constraint_object_id=f.object_id)
 +N'|'+f.delete_referential_action_desc+CASE WHEN f.is_disabled=1 OR f.is_not_trusted=1 OR f.update_referential_action<>0 THEN N'|UNTRUSTED_OR_CHANGED' ELSE N'' END
FROM sys.foreign_keys f JOIN sys.tables t ON t.object_id=f.parent_object_id JOIN sys.schemas s ON s.schema_id=t.schema_id
JOIN sys.tables rt ON rt.object_id=f.referenced_object_id JOIN sys.schemas rs ON rs.schema_id=rt.schema_id
WHERE t.is_ms_shipped=0
UNION ALL
SELECT N'CHECK',s.name+N'.'+t.name,c.name,c.definition+CASE WHEN c.is_disabled=1 OR c.is_not_trusted=1 THEN N'|UNTRUSTED' ELSE N'' END
FROM sys.check_constraints c JOIN sys.tables t ON t.object_id=c.parent_object_id JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE t.is_ms_shipped=0;
INSERT @Actual SELECT N'DEFAULT',s.name+N'.'+t.name,c.name,d.definition
FROM sys.default_constraints d JOIN sys.tables t ON t.object_id=d.parent_object_id
JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.columns c ON c.object_id=t.object_id AND c.column_id=d.parent_column_id;
-- Preserve literal case, whitespace, brackets and parentheses: these can change filter/default semantics.
DECLARE @Kind nvarchar(10),@Table nvarchar(260),@Object nvarchar(128),@Value nvarchar(max),@Normalized nvarchar(max),@Position int,@Quoted bit,@Character nchar(1);
DECLARE Definitions CURSOR LOCAL FAST_FORWARD FOR SELECT Kind,TableName,ObjectName,Definition FROM @Actual;
OPEN Definitions;
FETCH NEXT FROM Definitions INTO @Kind,@Table,@Object,@Value;
WHILE @@FETCH_STATUS=0
BEGIN
 SET @Normalized=N''; SET @Position=1; SET @Quoted=0;
 WHILE @Position<=LEN(@Value)
 BEGIN
  SET @Character=SUBSTRING(@Value,@Position,1);
  IF @Character=N'''' SET @Quoted=1-@Quoted;
  IF @Quoted=1 SET @Normalized+=@Character;
  ELSE IF @Character NOT IN (N' ',N'(',N')',N'[',N']',CHAR(9),CHAR(10),CHAR(13)) SET @Normalized+=LOWER(@Character);
  SET @Position+=1;
 END;
 UPDATE @Actual SET Definition=@Normalized WHERE Kind=@Kind AND TableName=@Table AND ObjectName=@Object;
 FETCH NEXT FROM Definitions INTO @Kind,@Table,@Object,@Value;
END;
CLOSE Definitions; DEALLOCATE Definitions;
IF EXISTS (SELECT Kind,TableName,ObjectName,Definition FROM #ExpectedSchema WHERE Phase=@Phase
 EXCEPT SELECT Kind,TableName,ObjectName,Definition FROM @Actual WHERE Kind<>N'DEFAULT')
 OR EXISTS (SELECT Kind,TableName,ObjectName,Definition FROM @Actual WHERE Kind<>N'DEFAULT'
 EXCEPT SELECT Kind,TableName,ObjectName,Definition FROM #ExpectedSchema WHERE Phase=@Phase)
BEGIN
 SELECT N'SchemaMissingOrDifferent' AS Finding,* FROM
 (SELECT Kind,TableName,ObjectName,Definition FROM #ExpectedSchema WHERE Phase=@Phase
 EXCEPT SELECT Kind,TableName,ObjectName,Definition FROM @Actual WHERE Kind<>N'DEFAULT') d;
 SELECT N'SchemaUnexpectedOrDifferent' AS Finding,* FROM
 (SELECT Kind,TableName,ObjectName,Definition FROM @Actual WHERE Kind<>N'DEFAULT'
 EXCEPT SELECT Kind,TableName,ObjectName,Definition FROM #ExpectedSchema WHERE Phase=@Phase) d;
 THROW 51010,N'Schema does not match the expected Designer. Stop and review; no automatic repair.',1;
END;
-- EF adds initialization defaults not retained in the Designer model. Check source defaults separately.
IF EXISTS (SELECT 1 FROM #ExpectedDefaults e LEFT JOIN @Actual d
 ON d.Kind=N'DEFAULT' AND d.TableName=e.SchemaName+N'.'+e.TableName AND d.ObjectName=e.ColumnName
 WHERE e.Phase=@Phase AND (d.ObjectName IS NULL OR d.Definition NOT IN (e.Definition,
 CASE WHEN e.Definition=N'0' THEN N'cast0asbit' ELSE e.Definition END,
 CASE WHEN e.Definition=N'0' THEN N'convertbit,0' ELSE e.Definition END)))
 THROW 51010,N'A required source default is missing or different; review manually.',1;
IF EXISTS (SELECT 1 FROM #NoDefaults e JOIN @Actual d
 ON d.Kind=N'DEFAULT' AND d.TableName=e.SchemaName+N'.'+e.TableName AND d.ObjectName=e.ColumnName WHERE e.Phase=@Phase)
 THROW 51010,N'Unexpected default on a new migration column; review manually.',1;
"""


def schema_rows(phase):
    rows = []
    for table in phase["Tables"]:
        name = table["Schema"] + "." + table["Name"]
        rows.append(("TABLE", name, "", ""))
        for col in table["Columns"]:
            definition = col["Type"].replace(" ", "") + f"|{int(col['IsNullable'])}|{int(col['Identity'])}"
            if col["Identity"]:
                definition += "|1,1"
            rows.append(("COLUMN", name, col["Name"], definition))
        rows += [("PK" if k["Primary"] else "UQ", name, k["Name"], ",".join(k["Columns"])) for k in table["Keys"]]
        rows += [("INDEX", name, i["Name"], f"{int(i['IsUnique'])}|{i['Filter'] or ''}|" + ",".join(i["Columns"])) for i in table["Indexes"]]
        for f in table["ForeignKeys"]:
            delete = {"NoAction": "NO_ACTION", "Restrict": "NO_ACTION", "Cascade": "CASCADE", "SetNull": "SET_NULL"}[f["Delete"]]
            rows.append(("FK", name, f["Name"], ",".join(f["Columns"]) + "|" + f["TargetSchema"] + "." + f["Target"] + "|" + ",".join(f["TargetColumns"]) + "|" + delete))
        for c in table["Checks"]:
            # SQL Server persists CHECK IN lists as reversed OR-equalities, unlike index filters.
            sql = re.sub(r"\[([^]]+)\]\s+IN\s*\((N'(?:''|[^'])*'(?:\s*,\s*N'(?:''|[^'])*')*)\)",
                         lambda m: " OR ".join("[" + m[1] + "]=" + v for v in reversed(re.findall(r"N'(?:''|[^'])*'", m[2]))), c["Sql"], flags=re.I)
            rows.append(("CHECK", name, c["Name"], sql))
    return [(k, t, o, normalize(d)) for k, t, o, d in rows]


def values_insert(table, rows):
    # SQL Server limits INSERT ... VALUES to 1000 rows.
    return "\n".join("INSERT " + table + " VALUES\n" + ",\n".join("(" + ",".join(str(v) if isinstance(v, int) else literal(v) for v in row) + ")" for row in rows[i:i+500]) + ";" for i in range(0, len(rows), 500))


def finding(name, query):
    return (f"\n;WITH Hits AS ({query}) SELECT {literal(name)} AS Finding,COUNT_BIG(*) AS Affected FROM Hits;\n"
            f";WITH Hits AS ({query}) SELECT {literal(name)} AS Finding,h.* FROM Hits h;\n")


def build_preflight(history, metadata):
    expected = ",\n".join(f"({i+1},{literal(mid)})" for i,mid in enumerate(history))
    query = f"SELECT COALESCE(e.MigrationId,h.MigrationId) AS MigrationId,CASE WHEN e.MigrationId IS NULL THEN 'Unexpected' ELSE 'Missing' END AS Problem FROM (SELECT MigrationId FROM (VALUES {expected}) ids(Ordinal,MigrationId) WHERE Ordinal<=(SELECT COUNT(*) FROM __EFMigrationsHistory)) e FULL JOIN __EFMigrationsHistory h ON h.MigrationId=e.MigrationId WHERE e.MigrationId IS NULL OR h.MigrationId IS NULL"
    result = "-- Reviewed READ-ONLY discovery/preflight for supported prefixes 14..26. Original readonly file is preserved.\n-- Pending schema is distinct from drift in an applied migration; no optional-column binding.\n-- Summary + key-only detail result sets; no credentials, tokens, or account login fields.\n"
    result += "SET NOCOUNT ON;\nSET QUOTED_IDENTIFIER ON;\n"
    result += "SELECT SERVERPROPERTY('ServerName') AS ServerName,DB_NAME() AS DatabaseName,SERVERPROPERTY('ProductVersion') AS ProductVersion,compatibility_level,collation_name FROM sys.databases WHERE database_id=DB_ID();\n"
    result += finding("MigrationHistoryNotExactPrefix", query)
    result += finding("UnsupportedMigrationPrefix", "SELECT COUNT(*) AS AppliedCount FROM __EFMigrationsHistory HAVING COUNT(*) NOT BETWEEN 14 AND 26")
    columns = [(p['Phase'],t['Schema'],t['Name'],c['Name'],c['Type'].replace(' ',''),int(c['IsNullable'])) for p in metadata for t in p['Tables'] for c in t['Columns']]
    column_values = ",\n".join("("+",".join(str(x) if isinstance(x,int) else literal(x) for x in row)+")" for row in columns)
    required = "SELECT e.TableName,e.ColumnName,e.SqlType,e.IsNullable FROM (VALUES "+column_values+") e(Phase,SchemaName,TableName,ColumnName,SqlType,IsNullable) WHERE e.Phase=(SELECT COUNT(*) FROM __EFMigrationsHistory)"
    result += finding("MissingAppliedSchemaColumn", "SELECT e.* FROM ("+required+") e WHERE COL_LENGTH(N'dbo.'+e.TableName,e.ColumnName) IS NULL")
    result += finding("PendingCodSettlementSchema", "SELECT v.ColumnName,19 AS IntroducedInMigration FROM (VALUES (N'ThoiGianNop'),(N'ThoiGianDoiSoat'),(N'MaNguoiNhanNop'),(N'MaNguoiDoiSoat')) v(ColumnName) WHERE COL_LENGTH(N'dbo.ThanhToan',v.ColumnName) IS NULL AND (SELECT COUNT(*) FROM __EFMigrationsHistory)<19")
    result += "SELECT MigrationId,ProductVersion FROM __EFMigrationsHistory ORDER BY MigrationId;\n"
    shippers = "SELECT ur.UserId FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId WHERE r.TenVaiTroChuanHoa IN (N'SHIPPER',N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF')"
    role_jobs = "N'WarehouseShipper',N'InterWarehouseShipper',N'WarehouseStaff',N'Shipper'"
    findings = {
        "NullOrUnknownRole": "SELECT MaVaiTro,TenVaiTroChuanHoa FROM VaiTro WHERE TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa NOT IN (N'ADMIN',N'CUSTOMER',N'SHIPPER',N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF')",
        "DuplicateNormalizedRole": "SELECT MaVaiTro,TenVaiTroChuanHoa FROM (SELECT MaVaiTro,TenVaiTroChuanHoa,COUNT_BIG(*) OVER(PARTITION BY TenVaiTroChuanHoa) AS n FROM VaiTro) x WHERE n>1",
        "FixedRoleIdCollision": "SELECT MaVaiTro,TenVaiTroChuanHoa FROM VaiTro WHERE (MaVaiTro=N'SDMS_ROLE_SHIPPER' AND (TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa<>N'SHIPPER')) OR (MaVaiTro=N'SDMS_ROLE_ADMIN' AND (TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa<>N'ADMIN')) OR (MaVaiTro=N'SDMS_ROLE_CUSTOMER' AND (TenVaiTroChuanHoa IS NULL OR TenVaiTroChuanHoa<>N'CUSTOMER'))",
        "ShipperWithAdminOrCustomer": f"SELECT DISTINCT ur.UserId FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId WHERE ur.UserId IN ({shippers}) AND r.TenVaiTroChuanHoa IN (N'ADMIN',N'CUSTOMER')",
        "EmployeeWithoutUser": "SELECT MaNhanVien,ChucVu FROM NhanVien WHERE UserId IS NULL",
        "EmployeeRoleMismatch": f"SELECT n.MaNhanVien,n.UserId,n.ChucVu FROM NhanVien n WHERE n.UserId IS NOT NULL AND (n.ChucVu IS NULL OR n.ChucVu NOT IN (N'Admin',{role_jobs}) OR (n.ChucVu=N'Admin' AND NOT EXISTS (SELECT 1 FROM NguoiDung_VaiTro ur JOIN VaiTro r ON r.MaVaiTro=ur.RoleId WHERE ur.UserId=n.UserId AND r.TenVaiTroChuanHoa=N'ADMIN')) OR (n.ChucVu IN ({role_jobs}) AND n.UserId NOT IN ({shippers})) OR (n.UserId IN ({shippers}) AND n.ChucVu NOT IN ({role_jobs})))",
        "ShipperWithoutEmployee": f"SELECT DISTINCT ur.UserId FROM ({shippers}) ur WHERE NOT EXISTS(SELECT 1 FROM NhanVien n WHERE n.UserId=ur.UserId)",
        "LegacyRoleClaimsNeedReview": "SELECT c.Id,c.RoleId,c.ClaimType FROM VaiTro_Claim c JOIN VaiTro r ON r.MaVaiTro=c.RoleId WHERE r.TenVaiTroChuanHoa IN (N'WAREHOUSESHIPPER',N'INTERWAREHOUSESHIPPER',N'WAREHOUSESTAFF')",
        "DuplicateActiveJourneys": "SELECT MaHanhTrinh,MaDonHang,TrangThai FROM (SELECT MaHanhTrinh,MaDonHang,TrangThai,COUNT_BIG(*) OVER(PARTITION BY MaDonHang) AS n FROM HanhTrinhDonHang WHERE TrangThai IN (N'Chờ Admin xuất kho',N'Chờ shipper lấy',N'Chờ shipper lấy hàng',N'Đã nhận hàng',N'Đang giao')) x WHERE n>1",
        "DuplicateHeldInventory": "SELECT MaKhoHang,MaDonHang,TrangThai FROM (SELECT MaKhoHang,MaDonHang,TrangThai,COUNT_BIG(*) OVER(PARTITION BY MaDonHang) AS n FROM TonKho WHERE TrangThai IN (N'Trong kho',N'Tạm giữ')) x WHERE n>1",
        "UnknownJourneyState": "SELECT MaHanhTrinh,MaDonHang,TrangThai FROM HanhTrinhDonHang WHERE TrangThai IS NULL OR TrangThai NOT IN (N'Chờ Admin xuất kho',N'Chờ shipper lấy',N'Chờ shipper lấy hàng',N'Đã nhận hàng',N'Đang giao',N'Giao hàng thành công',N'Giao hàng thất bại',N'Thành công',N'Đã thu hồi phân công')",
        "OutcomeWithoutAcceptanceTime": "SELECT MaHanhTrinh,MaDonHang,TrangThai,ThoiGianTiepNhan FROM HanhTrinhDonHang WHERE TrangThai IN (N'Giao hàng thành công',N'Giao hàng thất bại',N'Thành công') AND ThoiGianTiepNhan IS NULL",
        "OutcomeTimeTieNeedsReview": "SELECT MaHanhTrinh,MaDonHang,ThoiGianTiepNhan FROM (SELECT MaHanhTrinh,MaDonHang,ThoiGianTiepNhan,COUNT_BIG(*) OVER(PARTITION BY MaDonHang,ThoiGianTiepNhan) AS n FROM HanhTrinhDonHang WHERE TrangThai IN (N'Giao hàng thành công',N'Giao hàng thất bại',N'Thành công')) x WHERE n>1",
        "WaitingJourneyAlreadyExportedOrWrongOrder": "SELECT h.MaHanhTrinh,h.MaDonHang,h.TrangThai FROM HanhTrinhDonHang h WHERE h.TrangThai IN (N'Chờ shipper lấy',N'Chờ shipper lấy hàng') AND (EXISTS(SELECT 1 FROM XuatKho x WHERE x.MaHanhTrinh=h.MaHanhTrinh) OR NOT EXISTS(SELECT 1 FROM DonHang d WHERE d.MaDonHang=h.MaDonHang AND d.TrangThaiDonHang=N'Đã phân công'))",
        "ReceivedJourneyWithoutExport": "SELECT h.MaHanhTrinh,h.MaDonHang,h.TrangThai FROM HanhTrinhDonHang h WHERE h.TrangThai IN (N'Đã nhận hàng',N'Đang giao') AND NOT EXISTS(SELECT 1 FROM XuatKho x WHERE x.MaHanhTrinh=h.MaHanhTrinh AND x.MaDonHang=h.MaDonHang)",
        "DuplicateGroupIdOrName": "SELECT MaNhomHang,TenNhomHang FROM (SELECT MaNhomHang,TenNhomHang,COUNT_BIG(*) OVER(PARTITION BY MaNhomHang) AS ids,COUNT_BIG(*) OVER(PARTITION BY TenNhomHang) AS names FROM NhomHang) x WHERE ids>1 OR names>1",
        "DuplicateLegacyCodAccount": "SELECT MaThanhToan,MaDonHang FROM (SELECT MaThanhToan,MaDonHang,COUNT_BIG(*) OVER(PARTITION BY MaDonHang) AS n FROM ThanhToan WHERE PhuongThucThanhToan IN (N'COD',N'Tiền mặt (COD)')) x WHERE n>1",
        "LegacyCodNeedsEvidence": "SELECT p.MaThanhToan,p.MaDonHang,p.MaShipper,p.SoTienThanhToan,p.PhuongThucThanhToan,p.TrangThaiThanhToan,p.ThoiGianThanhToan,TRY_CONVERT(datetime2,NULLIF((SELECT p.* FOR XML PATH('p'),TYPE).value('string((p/ThoiGianNop/text())[1])','nvarchar(50)'),N'')) AS ThoiGianNop,TRY_CONVERT(datetime2,NULLIF((SELECT p.* FOR XML PATH('p'),TYPE).value('string((p/ThoiGianDoiSoat/text())[1])','nvarchar(50)'),N'')) AS ThoiGianDoiSoat FROM ThanhToan p WHERE p.PhuongThucThanhToan IN (N'COD',N'Tiền mặt (COD)')",
        "DisabledOrUntrustedForeignKey": "SELECT name AS ConstraintName,OBJECT_NAME(parent_object_id) AS TableName FROM sys.foreign_keys WHERE is_disabled=1 OR is_not_trusted=1",
        "DisabledOrUntrustedCheck": "SELECT name AS ConstraintName,OBJECT_NAME(parent_object_id) AS TableName FROM sys.check_constraints WHERE is_disabled=1 OR is_not_trusted=1",
        "DisabledUniqueIndex": "SELECT name AS IndexName,OBJECT_NAME(object_id) AS TableName FROM sys.indexes WHERE is_unique=1 AND (is_disabled=1 OR is_hypothetical=1)",
    }
    seed_source = (ROOT / "Data/Migrations/20261207075150_AddWarehouseInspectionAndFeeApproval.cs").read_text(encoding="utf-8-sig")
    seeds = re.findall(r"VALUES \(N'(XL_[^']+)',N'([^']+)',N'[^']+'\)", seed_source)
    assert len(seeds) == 7
    seed_values = ",".join("(" + literal(key) + "," + literal(name) + ")" for key, name in seeds)
    findings["ClassificationSeedMeaningConflict"] = "SELECT g.MaNhomHang,g.TenNhomHang,e.ExpectedName FROM NhomHang g JOIN (VALUES " + seed_values + ") e(Id,ExpectedName) ON e.Id=g.MaNhomHang WHERE g.TenNhomHang IS NULL OR g.TenNhomHang<>e.ExpectedName"
    for name, query in findings.items():
        result += finding(name, query)
    # Missing tables can be deferred by SQL Server; optional columns must still be XML-projected.
    exports = "SELECT x.MaXuatKho,x.MaDonHang,x.MaHanhTrinh,CASE WHEN (SELECT x.* FOR XML PATH('x'),TYPE).exist('x/MaLenhChuyen')=1 THEN (SELECT x.* FOR XML PATH('x'),TYPE).value('(x/MaLenhChuyen/text())[1]','nvarchar(20)') ELSE NULL END AS MaLenhChuyen FROM XuatKho x"
    result += finding("ExportJourneyReferencesMismatch", "SELECT x.MaXuatKho,x.MaDonHang,x.MaHanhTrinh FROM XuatKho x LEFT JOIN HanhTrinhDonHang h ON h.MaHanhTrinh=x.MaHanhTrinh WHERE x.MaHanhTrinh IS NOT NULL AND (h.MaHanhTrinh IS NULL OR h.MaDonHang<>x.MaDonHang)")
    result += "\nIF OBJECT_ID(N'dbo.LenhChuyenKho',N'U') IS NOT NULL\nBEGIN\n" + finding("ExportTransferReferencesMismatch", "SELECT x.* FROM ("+exports+") x LEFT JOIN LenhChuyenKho l ON l.MaLenhChuyen=x.MaLenhChuyen WHERE (x.MaLenhChuyen IS NOT NULL AND (l.MaLenhChuyen IS NULL OR l.MaDonHang<>x.MaDonHang)) OR (x.MaHanhTrinh IS NOT NULL AND x.MaLenhChuyen IS NOT NULL) OR (x.MaHanhTrinh IS NULL AND x.MaLenhChuyen IS NULL)") + "END;\n"
    result += "\nSELECT TrangThai,COUNT_BIG(*) AS Journeys FROM HanhTrinhDonHang GROUP BY TrangThai;\nSELECT PhuongThucThanhToan,TrangThaiThanhToan,COUNT_BIG(*) AS Payments,SUM(SoTienThanhToan) AS HistoricalAmount FROM ThanhToan GROUP BY PhuongThucThanhToan,TrangThaiThanhToan;\nSELECT MaNhomHang,TenNhomHang,MoTa FROM NhomHang WHERE MaNhomHang LIKE N'XL[_]%';\n"
    result += "SELECT OBJECT_NAME(object_id) AS TableName,name,is_unique,is_disabled,filter_definition FROM sys.indexes WHERE is_unique=1 AND object_id IN (SELECT object_id FROM sys.tables WHERE is_ms_shipped=0);\n"
    assert not re.search(r"\b(INSERT|UPDATE|DELETE|ALTER|DROP|CREATE|EXEC|MERGE|TRUNCATE|SELECT\s+INTO)\b", re.sub(r"--[^\n]*", "", result), re.I)
    return result


def main(start=22):
    assert normalize("[S] IN (N'Đang giao')") != normalize("[S] IN (N'Đanggiao')")
    assert normalize("[S] IN (N'Đang giao')") != normalize("[S] IN (N'đang giao')")
    for name, digest in ORIGINALS.items():
        assert hashlib.sha256((DOC / name).read_bytes()).hexdigest() == digest, f"Original changed: {name}"
    all_metadata = json.loads((ROOT / "obj/SomeeReview/schema.json").read_text(encoding="utf-8"))
    metadata = [p for p in all_metadata if p['Phase']>=start]
    history = sorted(p.stem for p in (ROOT / "Data/Migrations").glob("*.cs") if not p.name.endswith(".Designer.cs") and p.name != "ApplicationDbContextModelSnapshot.cs")
    assert len(history) == 26 and metadata[0]["MigrationId"] == history[start-1]
    raw = (DOC / f"somee-{start}-to-26.regenerated.sql").read_text(encoding="utf-8-sig")
    def ddl(sql):
        return re.findall(r"^CREATE TABLE [\s\S]*?^\);|^(?:ALTER TABLE|CREATE (?:UNIQUE )?INDEX|DROP INDEX)[^\n]*", sql, re.M)
    original = (DOC / "somee-22-to-26.preview.sql").read_text(encoding="utf-8-sig")
    if start==22:
        assert ddl(raw) == ddl(original), "Unexpected DDL difference from the original preview"
    phases = re.split(r"^BEGIN TRANSACTION;\s*", raw, flags=re.M)[1:]
    assert len(phases) == 26-start
    header = """:ON ERROR EXIT
-- SQLCMD mode REQUIRED. Use sqlcmd -b -V 11 -f 65001; never run in a client that ignores SQLCMD directives.
-- Supply -v ExpectedServer="exact SERVERPROPERTY ServerName" ExpectedDatabase="restored_copy" ExpectedAppliedCount="22".
-- Mandatory exact server/database/history/Designer checks happen before application DDL/DML.
-- Resume only after manual investigation: supply the actual committed prefix count (23..26).
-- Generated by scratch/build_somee_review.py from EF CLI output + all five Designer models.
-- SQLCMD substitutions are trusted operator input; do not include quotes or SQL in variable values.
-- One outer batch; each EF command keeps its own dynamic batch inside its phase transaction.
-- This preserves EF execution boundaries for new-column filtered indexes and custom DML variables.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
IF DB_NAME()<>N'$(ExpectedDatabase)' OR CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))<>N'$(ExpectedServer)'
 THROW 51010,N'Wrong server or database. No migration was attempted.',1;
IF DB_NAME() IN (N'master',N'model',N'msdb',N'tempdb') OR @@TRANCOUNT<>0
 THROW 51010,N'A dedicated target and a clean session are required.',1;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory',N'U') IS NULL
 THROW 51010,N'EF history missing; this script requires migration 22 or an explicitly reviewed resume.',1;
IF (SELECT compatibility_level FROM sys.databases WHERE database_id=DB_ID())<150
 THROW 51010,N'Compatibility below 150; current EF runtime requires separate compatibility review.',1;
DECLARE @StartCount int=TRY_CONVERT(int,N'$(ExpectedAppliedCount)');
IF @StartCount IS NULL OR @StartCount NOT BETWEEN 22 AND 26
 THROW 51010,N'ExpectedAppliedCount must be exactly 22 on first run, or an explicitly verified 23..26 on resume.',1;
DECLARE @LockResult int;
EXEC @LockResult=sys.sp_getapplock @Resource=N'SDMS_Migration_22_26',@LockMode=N'Exclusive',@LockOwner=N'Session',@LockTimeout=0;
IF @LockResult<0 THROW 51010,N'Another migration session owns the deployment lock.',1;
BEGIN TRY
CREATE TABLE #ExpectedHistory (Ordinal int NOT NULL PRIMARY KEY,MigrationId nvarchar(150) NOT NULL UNIQUE);
CREATE TABLE #ExpectedSchema (Phase int,Kind nvarchar(10),TableName nvarchar(260),ObjectName nvarchar(128),Definition nvarchar(max) COLLATE Latin1_General_100_BIN2);
CREATE TABLE #ExpectedDefaults (Phase int,SchemaName nvarchar(128),TableName nvarchar(128),ColumnName nvarchar(128),Definition nvarchar(max) COLLATE Latin1_General_100_BIN2);
CREATE TABLE #NoDefaults (Phase int,SchemaName nvarchar(128),TableName nvarchar(128),ColumnName nvarchar(128));
"""
    header = header.replace('migration 22',f'migration {start}').replace('"22"',f'"{start}"').replace('exactly 22',f'exactly {start}').replace('BETWEEN 22 AND 26',f'BETWEEN {start} AND 26').replace('(23..26)',f'({start+1}..26)').replace('verified 23..26',f'verified {start+1}..26').replace('all five Designer models','the supported Designer models').replace('SDMS_Migration_22_26','SDMS_Migration_14_26')
    header += values_insert("#ExpectedHistory", [(i+1, mid) for i, mid in enumerate(history)]) + "\n"
    rows = [(p["Phase"], *row) for p in metadata for row in schema_rows(p)]
    header += values_insert("#ExpectedSchema", rows) + "\n"
    defaults = [(p["Phase"], t["Schema"], t["Name"], c["Name"], normalize(c["DefaultValueSql"] or ("N'"+c["DefaultValue"]+"'" if isinstance(c["DefaultValue"], str) else str(c["DefaultValue"]).lower()))) for p in metadata for t in p["Tables"] for c in t["Columns"] if c["DefaultValue"] is not None or c["DefaultValueSql"]]
    for p in metadata:
        for introduced, table, col in [(17,"LenhChuyenKho","SoThuTuChang"),(24,"DonHang","PhienBanPhi"),(25,"DonHang","MienPhiHoan"),(25,"DonHang","SoLanGiaoKhach"),(26,"ThanhToan","CodRevision")]:
            if p["Phase"]>=introduced:
                defaults.append((p["Phase"],"dbo",table,col,"0"))
    header += values_insert("#ExpectedDefaults", defaults) + "\n"
    baseline_columns = {(t["Schema"],t["Name"],c["Name"]) for t in metadata[0]["Tables"] for c in t["Columns"]}
    no_defaults = [(p["Phase"],t["Schema"],t["Name"],c["Name"]) for p in metadata[1:] for t in p["Tables"] for c in t["Columns"]
                   if (t["Schema"],t["Name"],c["Name"]) not in baseline_columns
                   and not any(d[:4]==(p["Phase"],t["Schema"],t["Name"],c["Name"]) for d in defaults)]
    header += values_insert("#NoDefaults", no_defaults) + "\n"
    history_check = """IF (SELECT COUNT_BIG(*) FROM dbo.__EFMigrationsHistory)<>@Phase OR EXISTS
 (SELECT MigrationId FROM #ExpectedHistory WHERE Ordinal<=@Phase EXCEPT SELECT MigrationId FROM dbo.__EFMigrationsHistory) OR EXISTS
 (SELECT MigrationId FROM dbo.__EFMigrationsHistory EXCEPT SELECT MigrationId FROM #ExpectedHistory WHERE Ordinal<=@Phase)
 THROW 51010,N'Migration history is not the exact expected prefix. Stop and review.',1;"""
    header += "DECLARE @ValidateHistory nvarchar(max)=" + literal(history_check) + ";\n"
    header += "DECLARE @ValidateSchema nvarchar(max)=" + literal(CATALOG) + ";\n"
    header += "EXEC sys.sp_executesql @ValidateHistory,N'@Phase int',@Phase=@StartCount;\nEXEC sys.sp_executesql @ValidateSchema,N'@Phase int',@Phase=@StartCount;\n"
    for number, (part, mid) in enumerate(zip(phases, history[start:]), start+1):
        assert mid in part and part.count("COMMIT;") == 1
        body = re.sub(r"\s*COMMIT;\s*GO\s*$", "", part).strip()
        header += f"\n-- PHASE {number}: {mid}\nIF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId={literal(mid)})\nBEGIN\nBEGIN TRANSACTION;\n"
        header += f"EXEC sys.sp_executesql @ValidateHistory,N'@Phase int',@Phase={number-1};\n"
        commands = metadata[number-start]["SqlCommands"]
        history_insert = re.search(r"INSERT INTO \[__EFMigrationsHistory\][\s\S]*?;\s*$", body).group(0).strip()
        def canonical(sql):
            return re.sub(r"\s+", " ", re.sub(r"@var\d*\b", "@var", sql)).strip()
        assert canonical("\n".join(commands) + "\n" + history_insert) == canonical(body), f"EF command boundary export differs: {mid}"
        header += "\n".join("EXEC(" + literal(command.strip()) + ");" for command in commands) + "\n" + history_insert + "\n"
        header += f"EXEC sys.sp_executesql @ValidateHistory,N'@Phase int',@Phase={number};\nEXEC sys.sp_executesql @ValidateSchema,N'@Phase int',@Phase={number};\nCOMMIT;\nPRINT N'COMMITTED {number}: {mid}';\nEND\nELSE PRINT N'SKIPPED {number}: already applied; entry schema was validated';\n"
    header += """
EXEC sys.sp_executesql @ValidateHistory,N'@Phase int',@Phase=26;
EXEC sys.sp_executesql @ValidateSchema,N'@Phase int',@Phase=26;
EXEC sys.sp_releaseapplock @Resource=N'SDMS_Migration_22_26',@LockOwner=N'Session';
SELECT MigrationId,ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
END TRY
BEGIN CATCH
 IF XACT_STATE()<>0 ROLLBACK;
 EXEC sys.sp_releaseapplock @Resource=N'SDMS_Migration_22_26',@LockOwner=N'Session';
 SELECT MigrationId,ProductVersion FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
 THROW;
END CATCH;
"""
    header=header.replace('SDMS_Migration_22_26','SDMS_Migration_14_26')
    (DOC / f"somee-{start}-to-26.reviewed.sql").write_text(header, encoding="utf-8")
    (DOC / "somee-preflight.reviewed.readonly.sql").write_text(build_preflight(history,all_metadata), encoding="utf-8")
    assert header.count("BEGIN TRANSACTION;") == 26-start
    assert len(re.findall(r"^COMMIT;", header, re.M)) == 26-start
    for name in (f"somee-{start}-to-26.reviewed.sql", "somee-preflight.reviewed.readonly.sql"):
        path = DOC / name
        print(f"{name}: {path.stat().st_size} bytes; SHA256 {hashlib.sha256(path.read_bytes()).hexdigest()}")


if __name__ == "__main__":
    import argparse
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--from-count',type=int,choices=range(14,26),default=22)
    main(parser.parse_args().from_count)
