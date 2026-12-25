// Подготовка базы при запуске.
using Microsoft.EntityFrameworkCore;

namespace SportInformationSystem.Data;

internal static class AccountSchema
{
    // Projects created before staff login already have the sports tables.
    // Bring those databases up to date without recreating them.
    // Создаёт базу при первом запуске и добавляет недостающие таблицы и столбцы.
    public static async Task EnsureAsync(SportDb db)
    {
        await db.Database.EnsureCreatedAsync();


        await using var transaction = await db.BeginWriteAsync();
        await db.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'dbo.StaffAccounts', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.StaffAccounts (
                    Id int IDENTITY NOT NULL CONSTRAINT PK_StaffAccounts PRIMARY KEY,
                    Login nvarchar(40) NOT NULL,
                    NormalizedLogin nvarchar(40) NOT NULL,
                    PasswordHash nvarchar(256) NOT NULL,
                    SecurityStamp uniqueidentifier NOT NULL,
                    Active bit NOT NULL,
                    CoachId int NULL CONSTRAINT FK_StaffAccounts_Coaches_CoachId REFERENCES dbo.Coaches(Id)
                );
                CREATE UNIQUE INDEX IX_StaffAccounts_NormalizedLogin ON dbo.StaffAccounts(NormalizedLogin);
                CREATE UNIQUE INDEX IX_StaffAccounts_CoachId ON dbo.StaffAccounts(CoachId) WHERE CoachId IS NOT NULL;
            END
            """);
        await db.Database.ExecuteSqlRawAsync("""
            IF COLUMNPROPERTY(OBJECT_ID(N'dbo.Results'), N'CoachId', 'AllowsNull') = 0
                ALTER TABLE dbo.Results ALTER COLUMN CoachId int NULL;
            IF COL_LENGTH(N'dbo.Teams', N'National') IS NULL
                ALTER TABLE dbo.Teams ADD [National] bit NOT NULL DEFAULT (0);
            IF COL_LENGTH(N'dbo.Competitions', N'International') IS NULL
                ALTER TABLE dbo.Competitions ADD International bit NOT NULL DEFAULT (0);
            IF COL_LENGTH(N'dbo.Results', N'TeamName') IS NULL
            BEGIN
                ALTER TABLE dbo.Results ADD TeamName nvarchar(120) NOT NULL DEFAULT (N'');
                EXEC(N'UPDATE r SET TeamName = t.Name FROM dbo.Results r JOIN dbo.Teams t ON r.TeamId = t.Id');
            END;
            IF COL_LENGTH(N'dbo.Results', N'CountryName') IS NULL
            BEGIN
                ALTER TABLE dbo.Results ADD CountryName nvarchar(120) NOT NULL DEFAULT (N'');
                EXEC(N'UPDATE r SET CountryName = c.Name FROM dbo.Results r JOIN dbo.Countries c ON r.CountryId = c.Id');
            END;
            """);
        await db.Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH(N'dbo.Athletes', N'Category') IS NULL
                ALTER TABLE dbo.Athletes ADD Category int NOT NULL DEFAULT (0);
            IF COL_LENGTH(N'dbo.Results', N'Category') IS NULL
                ALTER TABLE dbo.Results ADD Category int NOT NULL DEFAULT (0);
            IF COL_LENGTH(N'dbo.Records', N'Category') IS NULL
                ALTER TABLE dbo.Records ADD Category int NOT NULL DEFAULT (0);

            IF EXISTS (SELECT 1 FROM sys.indexes
                       WHERE object_id = OBJECT_ID(N'dbo.Records') AND name = N'IX_Records_DisciplineId')
                DROP INDEX IX_Records_DisciplineId ON dbo.Records;
            IF EXISTS (SELECT 1 FROM sys.indexes
                       WHERE object_id = OBJECT_ID(N'dbo.Records') AND name = N'IX_Records_DisciplineId_Category')
                DROP INDEX IX_Records_DisciplineId_Category ON dbo.Records;
            """);

        // Однократно распределяем старые рекорды по соревнованиям, сохраняя исходные результаты.
        var upgrade = await db.Database.SqlQueryRaw<int>(
            "SELECT CASE WHEN COL_LENGTH(N'dbo.Records', N'CompetitionId') IS NULL THEN 1 ELSE 0 END AS [Value]")
            .SingleAsync();
        if (upgrade == 1)
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE dbo.Records ADD CompetitionId int NULL");
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE r SET CompetitionId = s.CompetitionId
                FROM dbo.Records r JOIN dbo.Results s ON s.Id = r.SportResultId
                """);
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE dbo.Records ALTER COLUMN CompetitionId int NOT NULL");
            var groups = await db.Results.Select(x => new { x.CompetitionId, x.DisciplineId, x.Category })
                .Distinct().ToListAsync();
            foreach (var group in groups)
                await RecordHistory.RebuildAsync(db, group.CompetitionId, group.DisciplineId, group.Category);
        }
        await db.Database.ExecuteSqlRawAsync("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Records')
                           AND name = N'IX_Records_CompetitionId_DisciplineId_Category')
                CREATE UNIQUE INDEX IX_Records_CompetitionId_DisciplineId_Category
                ON dbo.Records(CompetitionId, DisciplineId, Category) WHERE [Current] = 1;
            """);
        await transaction.CommitAsync();
    }
}
