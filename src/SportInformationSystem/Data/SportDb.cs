// Контекст EF Core связывает объекты приложения с таблицами SQL Server.
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportInformationSystem.Models;

namespace SportInformationSystem.Data;

// Конструктор передаёт базовому DbContext настройки EF Core, включая провайдер SQL Server и строку подключения.
public sealed class SportDb(DbContextOptions<SportDb> options) : DbContext(options)
{
    public DbSet<Country> Countries => Set<Country>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Sport> Sports => Set<Sport>();
    public DbSet<Discipline> Disciplines => Set<Discipline>();
    public DbSet<Athlete> Athletes => Set<Athlete>();
    public DbSet<Coach> Coaches => Set<Coach>();
    public DbSet<Competition> Competitions => Set<Competition>();
    public DbSet<SportResult> Results => Set<SportResult>();
    public DbSet<Record> Records => Set<Record>();
    public DbSet<StaffAccount> StaffAccounts => Set<StaffAccount>();

    // Задаёт связи, ограничения и индексы для сущностей.
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Country>().HasIndex(x => x.Name).IsUnique();
        model.Entity<Country>().HasIndex(x => x.Code).IsUnique();
        model.Entity<Team>().HasIndex(x => new { x.CountryId, x.Name }).IsUnique();
        model.Entity<Sport>().HasIndex(x => x.Name).IsUnique();
        model.Entity<Discipline>().HasIndex(x => new { x.SportId, x.Name }).IsUnique();
        model.Entity<Competition>().HasIndex(x => new { x.Name, x.Date, x.Venue }).IsUnique();

        model.Entity<Team>().HasMany(x => x.Sports).WithMany().UsingEntity("TeamSport");
        model.Entity<Athlete>().HasMany(x => x.Teams).WithMany().UsingEntity("AthleteTeam");
        model.Entity<Coach>().HasMany(x => x.Teams).WithMany().UsingEntity("CoachTeam");
        model.Entity<SportResult>().Property(x => x.Value).HasPrecision(18, 6);
        model.Entity<SportResult>().ToTable(table =>
            table.HasCheckConstraint("CK_Result_Positive", "[Value] > 0"));
        model.Entity<SportResult>().HasIndex(x => new { x.AthleteId, x.Date });
        model.Entity<Record>().HasOne(x => x.SportResult).WithOne(x => x.Record)
            .HasForeignKey<Record>(x => x.SportResultId);
        model.Entity<Record>().HasIndex(x => new { x.CompetitionId, x.DisciplineId, x.Category }).IsUnique().HasFilter("[Current] = 1");

        model.Entity<StaffAccount>().HasIndex(x => x.NormalizedLogin).IsUnique();
        model.Entity<StaffAccount>().HasIndex(x => x.CoachId).IsUnique().HasFilter("[CoachId] IS NOT NULL");

        foreach (var foreignKey in model.Model.GetEntityTypes().SelectMany(x => x.GetForeignKeys()))
        {
            if (foreignKey.DeclaringEntityType.ClrType != typeof(Dictionary<string, object>))
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }

    // One transaction lock serializes changes to eligibility, results and the record chain.
    // Открывает транзакцию и запрашивает блокировку SQL Server для согласованной записи данных.
    public async Task<IDbContextTransaction> BeginWriteAsync()
    {
        var transaction = await Database.BeginTransactionAsync();
        try
        {
            await Database.ExecuteSqlRawAsync("""
                DECLARE @status int;
                EXEC @status = sys.sp_getapplock @Resource = N'SportInformationSystem.Write',
                    @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
                IF @status < 0 THROW 51000, N'Не удалось получить блокировку записи.', 1;
                """);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
