namespace AutoPulse.Core;

public static class DemoJournal
{
    public static Journal Create(DateOnly today)
    {
        return new Journal("Toyota Land Cruiser 200", [
            Entry(70, 59_900, JournalCategory.Fuel, "Заправка АИ-95", 2_450),
            Entry(55, 60_650, JournalCategory.Other, "Мойка", 650),
            Entry(45, 61_150, JournalCategory.Fuel, "Заправка АИ-95", 2_720),
            Entry(32, 61_800, JournalCategory.Repair, "Замена лампы ближнего света", 960),
            Entry(21, 62_350, JournalCategory.Service, "Осмотр тормозов", 1_500),
            Entry(12, 62_800, JournalCategory.Fuel, "Заправка АИ-95", 2_610),
            Entry(4, 63_200, JournalCategory.Fuel, "Заправка АИ-95", 2_810)
        ], [
            Plan("Замена масла", 165, 56_500, 270, 8_000, 6_500),
            Plan("Смена шин", 160, 55_800, 185, null, 4_000),
            Plan("Проверка тормозов", 21, 62_350, null, 4_000, 3_500),
            Plan("Продление ОСАГО", 251, 52_100, 365, null, 12_800)
        ], new Garage { Body = BodyStyle.Crossover, Year = 2017, Example = true });

        JournalEntry Entry(int daysAgo, int odometer, JournalCategory category, string title, decimal amount) =>
            new(Guid.NewGuid(), today.AddDays(-daysAgo), odometer, category, title, amount);

        MaintenancePlan Plan(string title, int daysAgo, int odometer, int? intervalDays, int? intervalKm, decimal budget) =>
            new(Guid.NewGuid(), title, today.AddDays(-daysAgo), odometer, intervalDays, intervalKm, budget,
                Part: title switch { "Замена масла" => "hood", "Смена шин" => "wheelBL", "Проверка тормозов" => "wheelFL", _ => null });
    }
}
