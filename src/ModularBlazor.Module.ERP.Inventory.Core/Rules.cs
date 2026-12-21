namespace ModularBlazor.Module.ERP.Inventory.Core;

/// <summary>The checks the aggregates share.</summary>
public static class Rules
{
    public const int NameMaxLength = 200;
    public const int CompanyCodeMaxLength = 20;
    public const int CodeMaxLength = 20;

    /// <summary>The largest quantity or value a decimal(19,4) column holds, kept well under so sums fit.</summary>
    public const decimal MaxAmount = 999_999_999_999m;

    /// <summary>A value in the company's currency: four decimals, halves away from zero.</summary>
    public static decimal Money(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero);

    /// <summary>A cost of one unit: six decimals.</summary>
    public static decimal Cost(decimal value) => decimal.Round(value, 6, MidpointRounding.AwayFromZero);

    /// <summary>A short code people type: English letters, digits and hyphens, upper case.</summary>
    public static string Code(string? code, int maxLength = CodeMaxLength)
    {
        var text = code?.Trim().ToUpperInvariant() ?? "";
        return text.Length > 0 && text.Length <= maxLength && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? text
            : throw new DomainException($"A code is 1 to {maxLength} English letters, digits or hyphens.");
    }

    public const int LotMaxLength = 50;
    public const int MaxSerialsPerLine = 500;
    public const int SerialsMaxLength = 20_000;

    /// <summary>A batch code or a serial number: letters, digits and <c>- _ . /</c>, upper case, up to <see cref="LotMaxLength"/>.</summary>
    public static string Lot(string? text, string what = "batch code")
    {
        var lot = text?.Trim().ToUpperInvariant() ?? "";
        return lot.Length is > 0 and <= LotMaxLength && lot.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '/')
            ? lot
            : throw new DomainException($"A {what} is 1 to {LotMaxLength} English letters, digits, hyphens, underscores, dots or slashes.");
    }

    /// <summary>The serial numbers typed in a box: separated by commas, semicolons, spaces or new lines. Each once.</summary>
    public static IReadOnlyList<string> SerialNumbers(string? text)
    {
        var parts = (text ?? "").Split([',', ';', ' ', '\n', '\r', '\t', '،', '؛'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > MaxSerialsPerLine) throw new DomainException($"A line takes at most {MaxSerialsPerLine} serial numbers; use more lines.");
        var serials = parts.Select(p => Lot(p, "serial number")).ToList();
        var twice = serials.GroupBy(s => s).FirstOrDefault(g => g.Count() > 1);
        if (twice is not null) throw new DomainException($"The serial number {twice.Key} is listed twice.");
        return serials;
    }

    public const string DefaultLedgerRole = "stock";
    public const int LedgerRoleMaxLength = 50;

    /// <summary>
    /// What Finance's posting rules call the account a warehouse's stock is booked to: lower case letters, digits and
    /// hyphens. Warehouses with the same role share an account; null or empty is <see cref="DefaultLedgerRole"/>.
    /// </summary>
    public static string LedgerRole(string? role)
    {
        var text = role?.Trim().ToLowerInvariant() ?? "";
        if (text.Length == 0) return DefaultLedgerRole;
        return text.Length <= LedgerRoleMaxLength && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? text
            : throw new DomainException($"A ledger role is 1 to {LedgerRoleMaxLength} English letters, digits or hyphens.");
    }

    /// <summary>The English and Arabic names; one of them may be left out and takes the other.</summary>
    public static (string En, string Ar) Names(string? nameEn, string? nameAr)
    {
        var en = nameEn?.Trim() ?? "";
        var ar = nameAr?.Trim() ?? "";
        if (en.Length == 0) en = ar;
        if (ar.Length == 0) ar = en;
        if (en.Length == 0) throw new DomainException("A name is needed, in English or Arabic.");
        if (en.Length > NameMaxLength || ar.Length > NameMaxLength)
            throw new DomainException($"A name is at most {NameMaxLength} characters.");
        return (en, ar);
    }
}
