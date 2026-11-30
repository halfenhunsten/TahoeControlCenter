using System;
using System.Globalization;

namespace TahoeControlCenter.Services;

public static class Loc
{
    public static bool IsPt =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase);

    public static string T(string pt, string en) => IsPt ? pt : en;
}
