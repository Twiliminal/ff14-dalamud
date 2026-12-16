namespace ECommons.LanguageHelpers;

public static class LocalizationExtensions
{
	public static string Loc(this string s)
	{
		if (Localization.CurrentLocalization.TryGetValue(s, out var value) && value != "" && value != null)
		{
			return value;
		}
		if (Localization.Logging)
		{
			Localization.CurrentLocalization[s] = "";
		}
		return s;
	}

	public static string Loc(this string s, params object[] values)
	{
		if (Localization.CurrentLocalization.TryGetValue(s, out var value) && value != "" && value != null)
		{
			s = value;
		}
		else if (Localization.Logging)
		{
			Localization.CurrentLocalization[s] = "";
		}
		foreach (object obj in values)
		{
			s = s.ReplaceFirst(Localization.PararmeterSymbol, obj.ToString());
		}
		return s;
	}
}
