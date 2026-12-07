namespace SY.Optimizer.Core.Branding;

public static class Brand
{
    public const string ProductName = "S.Y PC OPTIMIZER AI";
    public const string Owner = "S.Y Phone Truck";
    public const string TaglineHe = "פתרונות טכנולוגיים חכמים";
    public const string TaglineEn = "Smart technology solutions";
    public const string Website = "https://phonetruck.co.il";
    public const string Phone = "052-546-6304";
    public const string Dark = "#070b16";
    public const string Yellow = "#ffd21f";
    public const string Blue = "#1e6bff";
    public static string Version => typeof(Brand).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
}
