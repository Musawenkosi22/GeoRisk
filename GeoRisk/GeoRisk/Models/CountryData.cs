namespace GeoRisk.Models;

public static class CountryData
{
    public static readonly List<CountryInfo> All = new()
    {
        new("Vatican City", 800), new("Iceland", 390_000), new("Malta", 540_000),
        new("Luxembourg", 660_000), new("Botswana", 2_500_000), new("Namibia", 3_000_000),
        new("New Zealand", 5_200_000), new("Norway", 5_500_000), new("Switzerland", 9_000_000),
        new("Portugal", 10_400_000), new("Sweden", 10_500_000), new("Zimbabwe", 16_300_000),
        new("Netherlands", 18_000_000), new("Chile", 19_700_000), new("Zambia", 21_300_000),
        new("Australia", 27_000_000), new("Spain", 48_000_000), new("Kenya", 56_000_000),
        new("Italy", 59_000_000), new("South Africa", 64_000_000), new("France", 66_000_000),
        new("Tanzania", 68_000_000), new("United Kingdom", 69_000_000), new("Germany", 84_000_000),
        new("Turkey", 87_000_000), new("Iran", 91_000_000), new("Egypt", 114_000_000),
        new("Japan", 123_000_000), new("Mexico", 131_000_000), new("Russia", 144_000_000),
        new("Brazil", 212_000_000), new("Nigeria", 232_000_000), new("Pakistan", 251_000_000),
        new("Indonesia", 284_000_000), new("United States", 342_000_000),
        new("China", 1_410_000_000), new("India", 1_450_000_000)
    };
}