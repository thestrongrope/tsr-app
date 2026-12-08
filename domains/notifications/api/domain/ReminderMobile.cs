namespace Tsr.Notifications.Api.Domain;

/// <summary>
/// The digits-only number WhatsApp expects. Node: <c>notifier/mobile.js</c> <c>formatMobile</c> (:13). A number with a plus carries its country code (only its digits are kept); otherwise a leading 0 goes and
/// ten digits get 91 in front. Empty for no usable number. Deviation: more than 20 digits is empty too (the <c>teacher_mobile</c> column holds 20; Node's insert would fail the whole run on it).
/// </summary>
internal static class ReminderMobile
{
    public const int MaxDigits = 20;

    public static string Format(string? mobile)
    {
        var raw = (mobile ?? string.Empty).Trim();
        var digits = new string([.. raw.Where(char.IsAsciiDigit)]);
        if (raw.StartsWith('+'))
        {
            return digits.Length <= MaxDigits ? digits : string.Empty;
        }

        if (digits.StartsWith('0'))
        {
            digits = digits[1..];
        }

        if (digits.Length == 10)
        {
            digits = "91" + digits;
        }

        return digits.Length <= MaxDigits ? digits : string.Empty;
    }
}
