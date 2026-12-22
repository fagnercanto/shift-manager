using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Models;

namespace ShiftManager.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Shift> Shifts => Set<Shift>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(200);
            entity.HasIndex(e => e.Email).IsUnique();
            entity.Property(e => e.CountryCode).IsRequired().HasMaxLength(2);
        });

        modelBuilder.Entity<Shift>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Date).IsRequired();
            entity.Property(s => s.StartTime).IsRequired();
            entity.Property(s => s.EndTime).IsRequired();

            entity.HasIndex(s => new { s.EmployeeId, s.Date });

            entity.HasOne(s => s.Employee)
                  .WithMany(e => e.Shifts)
                  .HasForeignKey(s => s.EmployeeId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}