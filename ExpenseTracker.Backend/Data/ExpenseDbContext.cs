using ExpenseTracker.Backend.Domain;
using Microsoft.EntityFrameworkCore;

namespace ExpenseTracker.Backend.Data;

public sealed class ExpenseDbContext(DbContextOptions<ExpenseDbContext> options) : DbContext(options)
{
    public DbSet<ExpenseRecord> Expenses => Set<ExpenseRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var expense = modelBuilder.Entity<ExpenseRecord>();

        expense.ToTable("expenses");
        expense.HasKey(x => new { x.UserId, x.Id });

        expense.Property(x => x.UserId).HasMaxLength(128).IsRequired();
        expense.Property(x => x.Id).IsRequired();
        expense.Property(x => x.Currency).HasMaxLength(8).IsRequired();
        expense.Property(x => x.Category).HasMaxLength(80).IsRequired();
        expense.Property(x => x.Note).HasMaxLength(1024).IsRequired();
        expense.Property(x => x.ClientMutationId).HasMaxLength(64).IsRequired();
        expense.Property(x => x.Amount).HasPrecision(18, 2);

        expense.HasIndex(x => new { x.UserId, x.UpdatedAtUtc });
        expense.HasIndex(x => new { x.UserId, x.IsDeleted, x.SpentAtUtc });
    }
}
