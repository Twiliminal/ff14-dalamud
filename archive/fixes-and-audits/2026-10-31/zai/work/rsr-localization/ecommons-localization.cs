using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Game;
using ECommons.DalamudServices;
using ECommons.Logging;

namespace ECommons.LanguageHelpers;

public static class Localization
{
	public static string PararmeterSymbol = "??";

	public static string Separator = "==";

	internal static Dictionary<string, string> CurrentLocalization = new Dictionary<string, string>();

	internal static List<string> AvailableLanguages;

	public static bool Logging = false;

	public static string CurrentLanguage { get; internal set; } = null;

	public static string GameLanguageString
	{
		get
		{
			//IL_0005: Unknown result type (might be due to invalid IL or missing references)
			//IL_000a: Unknown result type (might be due to invalid IL or missing references)
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0025: Expected I4, but got Unknown
			ClientLanguage language = Svc.Data.Language;
			return (int)language switch
			{
				0 => "Japanese", 
				3 => "French", 
				2 => "German", 
				4 => "Chinese", 
				_ => "English", 
			};
		}
	}

	public static void Init(string Language = null)
	{
		CurrentLocalization.Clear();
		CurrentLanguage = null;
		if (Language != null)
		{
			string locFileLocation = GetLocFileLocation(Language);
			if (File.Exists(locFileLocation))
			{
				CurrentLanguage = Language;
				string[] array = File.ReadAllText(locFileLocation, Encoding.UTF8).Replace("\r\n", "\n").Replace("\r", "")
					.Split("\n");
				for (int i = 0; i < array.Length; i++)
				{
					string text = array[i].Replace("\\n", "\n");
					string[] array2 = text.Split(Separator);
					if (array2.Length == 2)
					{
						if (CurrentLocalization.ContainsKey(array2[0]))
						{
							PluginLog.Warning("[Localization] Duplicate localization entry " + array2[0] + " found in localization file " + locFileLocation);
						}
						CurrentLocalization[array2[0]] = array2[1];
					}
					else
					{
						PluginLog.Warning($"[Localization] Invalid entry {text} (line {i}) found in localization file {locFileLocation}");
					}
				}
				PluginLog.Information($"[Localization] Loaded {CurrentLocalization.Count} entries");
			}
			else
			{
				PluginLog.Information("[Localization] Requested localization file " + locFileLocation + " does not exists");
			}
		}
		else
		{
			PluginLog.Information("[Localization] No special localization");
		}
	}

	public static List<string> GetAvaliableLanguages(bool rescan = false)
	{
		if ((AvailableLanguages == null) | rescan)
		{
			int num = 1;
			List<string> list = new List<string>(num);
			CollectionsMarshal.SetCount(list, num);
			CollectionsMarshal.AsSpan(list)[0] = "English";
			AvailableLanguages = list;
			string[] files = Directory.GetFiles(Svc.PluginInterface.AssemblyLocation.DirectoryName);
			for (num = 0; num < files.Length; num++)
			{
				string fileName = Path.GetFileName(files[num]);
				if (fileName.StartsWith("Language") && fileName.EndsWith(".ini"))
				{
					string text = fileName;
					string text2 = text.Substring(8, text.Length - 4 - 8);
					if (!AvailableLanguages.Contains(text2))
					{
						AvailableLanguages.Add(text2);
					}
					PluginLog.Information("[Localization] Found language data " + text2);
				}
			}
		}
		return AvailableLanguages;
	}

	public static void Save(string lang)
	{
		File.WriteAllText(GetLocFileLocation(lang), CurrentLocalization.Select((KeyValuePair<string, string> x) => x.Key.Replace("\n", "\\n") + Separator + x.Value.Replace("\n", "\\n")).Join("\n"));
	}

	public static string GetLocFileLocation(string lang)
	{
		return Path.Combine(Svc.PluginInterface.AssemblyLocation.DirectoryName, "Language" + lang + ".ini");
	}

	public static string Loc(string s)
	{
		return s.Loc();
	}

	public static string Loc(string s, params object[] values)
	{
		return s.Loc(values);
	}
}
