namespace ModularBlazor.Module.ERP.Inventory.Core;

/// <summary>The checks the aggregates share.</summary>
public static class Rules
{
    public const int NameMaxLength = 200;
    public const int CompanyCodeMaxLength = 20;
    public const int CodeMaxLength = 20;

    /// <summary>A short code people type: English letters, digits and hyphens, upper case.</summary>
    public static string Code(string? code, int maxLength = CodeMaxLength)
    {
        var text = code?.Trim().ToUpperInvariant() ?? "";
        return text.Length > 0 && text.Length <= maxLength && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? text
            : throw new DomainException($"A code is 1 to {maxLength} English letters, digits or hyphens.");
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
