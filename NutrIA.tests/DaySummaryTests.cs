public class DaySummaryTests
{
    [Fact]
    public void Suma_las_comidas_del_dia()
    {
        var date = new DateOnly(2026, 12, 22);
        var meals = new List<Meal>
        {
            new() { UserId = "ana", Name = "Desayuno", Description = "", Calories = 400, ProteinG = 20, CarbsG = 50, FatG = 13 },
            new() { UserId = "ana", Name = "Almuerzo", Description = "", Calories = 700, ProteinG = 45, CarbsG = 70, FatG = 26 },
        };

        var day = DaySummary.From(date, meals);

        Assert.Equal((1100, 65, 120, 39), (day.Calories, day.ProteinG, day.CarbsG, day.FatG));
        Assert.Equal(0, DaySummary.From(date, []).Calories);
    }
}
