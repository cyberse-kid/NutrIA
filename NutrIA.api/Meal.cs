using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public class Meal
{
    public int Id { get; set; }
    [JsonIgnore]
    public string UserId { get; set; } = "";
    public DateTimeOffset EatenAt { get; set; }
    public DateOnly Date { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public int Calories { get; set; }
    public int ProteinG { get; set; }
    public int CarbsG { get; set; }
    public int FatG { get; set; }
}

public record DaySummary(DateOnly Date, int Calories, int ProteinG, int CarbsG, int FatG, List<Meal> Meals)
{
    public static DaySummary From(DateOnly date, List<Meal> meals) => new(
        date,
        meals.Sum(m => m.Calories),
        meals.Sum(m => m.ProteinG),
        meals.Sum(m => m.CarbsG),
        meals.Sum(m => m.FatG),
        meals);
}

public class NutriaDb(DbContextOptions<NutriaDb> options) : IdentityUserContext<IdentityUser>(options)
{
    public DbSet<Meal> Meals => Set<Meal>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        // Fuera de public: Supabase publica ese esquema en su API y dejaría a la vista usuarios y comidas.
        model.HasDefaultSchema("nutria");
        model.Entity<Meal>().HasIndex(m => new { m.UserId, m.Date });
        model.Entity<Meal>().HasOne<IdentityUser>().WithMany().HasForeignKey(m => m.UserId);
    }
}
