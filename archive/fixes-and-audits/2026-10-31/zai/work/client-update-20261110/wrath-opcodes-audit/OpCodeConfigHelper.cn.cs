using System;
using System.Collections.Generic;
using System.Linq;
using ECommons;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using Newtonsoft.Json;
using WrathCombo.Services;

namespace WrathCombo.Core;

public static class OpCodeConfigHelper
{
	public unsafe static void UpdateOpCodes()
	{
		try
		{
			string gameVer = ((Framework)Framework.Instance()).GameVersionString;
			if (Service.Configuration.OpCodes.GameVersion == gameVer)
			{
				return;
			}
			List<FFXIVOPCodes> list = JsonConvert.DeserializeObject<List<FFXIVOPCodes>>(WrathCombo.P.HTTPClient.GetStringAsync("https://cdn.jsdelivr.net/gh/karashiiro/FFXIVOpcodes@latest/opcodes.json").Result);
			if (list == null)
			{
				return;
			}
			Service.Configuration.OpCodesBackup = list;
			List<VersionToRetail> list2 = JsonConvert.DeserializeObject<List<VersionToRetail>>(WrathCombo.P.HTTPClient.GetStringAsync("https://raw.githubusercontent.com/xivdev/opcodediff/refs/heads/main/automation/ffxiv_versions_global.json").Result);
			VersionToRetail ver = default;
			if (list2 != null && GenericHelpers.TryGetFirst<VersionToRetail>((IEnumerable<VersionToRetail>)list2, (Func<VersionToRetail, bool>)((VersionToRetail x) => x.VersionString == gameVer), ref ver))
			{
				list.First((FFXIVOPCodes x) => x.Version == ver.RetailVersion);
				Service.Configuration.OpCodes.GameVersion = gameVer;
				Service.Configuration.OpCodes.RetailVersion = ver.RetailVersion;
				Service.Configuration.Save();
			}
		}
		catch (Exception ex)
		{
			GenericHelpers.Log(ex, "Issue updating OP Codes");
		}
	}
}
