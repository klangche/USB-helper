using System.Globalization;

namespace UsbHelper.App.Licensing;

/// <summary>The name shown for a licence in the window: the email's part before the @ as words, not the address itself.</summary>
public static class LicenceName
{
    /// <summary><c>linus.klang@example.com</c> is "Linus Klang", <c>klangche@example.com</c> is "Klangche": the part before the @ split on
    /// <c>. - _</c>, each word with a capital first letter. Without a usable name the text is returned as it is.</summary>
    public static string From(string email)
    {
        var local = email.Split('@')[0];
        var words = local.Split(['.', '-', '_'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(word => char.ToUpper(word[0], CultureInfo.CurrentCulture) + word[1..]);
        var name = string.Join(' ', words);
        return name.Length > 0 ? name : email;
    }
}
