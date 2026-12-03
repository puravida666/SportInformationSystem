using Microsoft.EntityFrameworkCore;

namespace SportInformationSystem.Data;

internal static class AccountSchema
{
    // Projects created before staff login already have the sports tables.
    // Bring those databases up to date without recreating them.
    public static async Task EnsureAsync(SportDb db)
    {
        await db.Database.EnsureCreatedAsync();
        if (await HasStaffTableAsync(db)) return;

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
        await transaction.CommitAsync();
    }

    private static Task<bool> HasStaffTableAsync(SportDb db) =>
        db.Database.SqlQuery<bool>($"""
            SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'dbo.StaffAccounts', N'U') IS NULL THEN 0 ELSE 1 END) AS [Value]
            """).SingleAsync();
}
