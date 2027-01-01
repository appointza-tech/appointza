using System.Globalization;

namespace appointza.Utils
{
    /// <summary>Indian rupee formatting shared by emails, templates, Salespilot, and reports.</summary>
    public static class InrFormatter
    {
        static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

        public static string Format(decimal amount, bool includeSymbol = true)
        {
            var number = amount.ToString("#,##0.##", India);
            return includeSymbol ? "₹" + number : number;
        }

        public static string Format(decimal? amount, bool includeSymbol = true)
            => Format(amount ?? 0, includeSymbol);

        public static string FormatOrDash(decimal amount)
            => amount > 0 ? Format(amount) : "—";
    }
}
