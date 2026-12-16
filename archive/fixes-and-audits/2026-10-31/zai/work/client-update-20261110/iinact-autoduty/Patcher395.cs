using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AutoDuty.Configurations;
using AutoDuty.Data;
using ECommons.DalamudServices;

namespace AutoDuty.Updater;

public class Patcher
{
	internal static Task<bool>? PatcherTask;

	internal static Enums.ActionState PatcherState
	{
		get
		{
			Task<bool> patcherTask = PatcherTask;
			if (patcherTask == null || patcherTask.IsCompleted || patcherTask.IsCanceled || patcherTask.IsFaulted)
			{
				return Enums.ActionState.None;
			}
			return Enums.ActionState.Running;
		}
	}

	internal static void Patch(bool skipMD5 = false, bool startup = false)
	{
		if (PatcherTask == null && (!startup || ConfigurationMain.Instance.UpdatePathsOnStartup))
		{
			PatcherTask = Task.Run(() => PatchTask(skipMD5));
			PatcherTask.ContinueWith((Task<bool> t) =>
			{
				OnPatcherTaskCompleted(t.IsCompletedSuccessfully);
			});
		}
	}

	private static void OnPatcherTaskCompleted(bool success)
	{
		if (((PatcherTask != null) & success) && PatcherTask.Result)
		{
			Svc.Log.Info("Patching Complete", Array.Empty<object>());
		}
		PatcherTask = null;
	}

	public static async Task<bool> PatchTask(bool skipMD5)
	{
		Svc.Log.Info("Patching Started", Array.Empty<object>());
		try
		{
			IEnumerable<FileInfo> source = AutoDuty.Plugin.pathsDirectory.EnumerateFiles("*.json", SearchOption.AllDirectories);
			Dictionary<string, string> localFilesDictionary = (skipMD5 ? new Dictionary<string, string>() : source.ToDictionary((FileInfo fileInfo) => fileInfo.Name, (FileInfo fileInfo) => Convert.ToHexString(FileHelper.CalculateMD5(fileInfo.FullName))));
			(Dictionary<string, string>, Dictionary<string, string>) tuple = await GitHubHelper.GetPathUpdateInfoAsync();
			Dictionary<string, string> item = tuple.Item1;
			Dictionary<string, string> del = tuple.Item2;
			HashSet<string> doNotUpdatePathFiles = ConfigurationMain.Instance.DoNotUpdatePathFiles;
			if (item != null)
			{
				IEnumerable<KeyValuePair<string, string>> enumerable = item.Where((KeyValuePair<string, string> kvp) => !doNotUpdatePathFiles.Contains(kvp.Key) && (!localFilesDictionary.ContainsKey(kvp.Key) || !localFilesDictionary[kvp.Key].Equals(kvp.Value, StringComparison.OrdinalIgnoreCase)));
				foreach (KeyValuePair<string, string> file in enumerable)
				{
					bool flag = await GitHubHelper.DownloadFileAsync("https://raw.githubusercontent.com/erdelf/AutoDuty/refs/heads/master/AutoDuty/Paths/" + file.Key, AutoDuty.Plugin.pathsDirectory.FullName + "/" + file.Key);
					Svc.Log.Info(flag ? ("Successfully downloaded: " + file.Key) : ("Failed to download: " + file.Key), Array.Empty<object>());
				}
			}
			if (del != null)
			{
				foreach (KeyValuePair<string, string> item2 in del.Where((KeyValuePair<string, string> kvp) => !doNotUpdatePathFiles.Contains(kvp.Key) && localFilesDictionary.ContainsKey(kvp.Key) && localFilesDictionary[kvp.Key].Equals(kvp.Value, StringComparison.OrdinalIgnoreCase)))
				{
					File.Delete(AutoDuty.Plugin.pathsDirectory.FullName + "/" + item2.Key);
					Svc.Log.Info("Deleted " + item2.Key, Array.Empty<object>());
				}
			}
			return true;
		}
		catch (Exception value)
		{
			Svc.Log.Error($"error patching path files: {value}", Array.Empty<object>());
			return false;
		}
	}
}
