using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using EdgeTTS.Models;

namespace IINACT.TextToSpeech;

public class EdgeTTSWindow : Window
{
	private readonly EdgeTTSManager _manager;

	private bool _shouldMigrateFiles;

	private readonly Plugin _plugin;

	private string _newRuleFrom = "";

	private string _newRuleTo = "";

	public EdgeTTSWindow(EdgeTTSManager manager, Plugin plugin)
		: base("EdgeTTS设置")
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		WindowSizeConstraints value = new WindowSizeConstraints();
		value.MinimumSize = new Vector2(400f, 300f);
		value.MaximumSize = new Vector2(float.MaxValue, float.MaxValue);
		((Window)this).SizeConstraints = value;
		_manager = manager;
		_plugin = plugin;
	}

	public void Show()
	{
		((Window)this).IsOpen = true;
	}

	public override void Draw()
	{
		//IL_0041: Unknown result type (might be due to invalid IL or missing references)
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_03a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0400: Unknown result type (might be due to invalid IL or missing references)
		//IL_0450: Unknown result type (might be due to invalid IL or missing references)
		//IL_046e: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_04bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_04c1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ec: Unknown result type (might be due to invalid IL or missing references)
		//IL_0526: Unknown result type (might be due to invalid IL or missing references)
		//IL_0539: Unknown result type (might be due to invalid IL or missing references)
		//IL_053f: Unknown result type (might be due to invalid IL or missing references)
		//IL_056a: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_05b4: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_0127: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_014e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0153: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0620: Unknown result type (might be due to invalid IL or missing references)
		//IL_0155: Unknown result type (might be due to invalid IL or missing references)
		//IL_0641: Unknown result type (might be due to invalid IL or missing references)
		//IL_0754: Unknown result type (might be due to invalid IL or missing references)
		//IL_0763: Unknown result type (might be due to invalid IL or missing references)
		//IL_0656: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b10: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b51: Unknown result type (might be due to invalid IL or missing references)
		//IL_078c: Unknown result type (might be due to invalid IL or missing references)
		//IL_07a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_07b8: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bd9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c0d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c38: Unknown result type (might be due to invalid IL or missing references)
		//IL_082d: Unknown result type (might be due to invalid IL or missing references)
		//IL_096f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0993: Unknown result type (might be due to invalid IL or missing references)
		//IL_09bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_06d1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f8: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fd: Unknown result type (might be due to invalid IL or missing references)
		//IL_023c: Unknown result type (might be due to invalid IL or missing references)
		//IL_023e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0243: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c5c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c62: Unknown result type (might be due to invalid IL or missing references)
		//IL_08ba: Unknown result type (might be due to invalid IL or missing references)
		//IL_0a10: Unknown result type (might be due to invalid IL or missing references)
		//IL_09ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_0245: Unknown result type (might be due to invalid IL or missing references)
		//IL_092e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0303: Unknown result type (might be due to invalid IL or missing references)
		EdgeTTSConfig config = _manager.GetConfig();
		VoiceEntry[] availableVoiceEntries = _manager.GetAvailableVoiceEntries();
		List<AudioDevice> devices = _manager.GetAvailableDevices();
		ImGui.Columns(2, ImU8String.op_Implicit("EdgeTTSSettingsColumns"), true);
		ImGui.Separator();
		ChildDisposable val = ImRaii.Child(ImU8String.op_Implicit("VoiceListChild"), new Vector2(ImGui.GetContentRegionAvail().X, -1f), true);
		try
		{
			if (ChildDisposable.op_Implicit(val))
			{
				IGrouping<string, VoiceEntry>[] array = (from v in availableVoiceEntries
					group v by v.LanguageCode into g
					orderby GetLanguagePriority(g.Key), GetPreferredLanguageFolderName(g.Key, g.First().LanguageDisplayName)
					select g).ToArray();
				foreach (IGrouping<string, VoiceEntry> grouping in array)
				{
					string text = GetPreferredLanguageFolderName(grouping.Key, grouping.First().LanguageDisplayName);
					ImU8String val2 = new ImU8String(7, 2);
					val2.AppendFormatted<string>(text);
					val2.AppendLiteral("##lang_");
					val2.AppendFormatted<string>(grouping.Key);
					TreeNodeDisposable val3 = ImRaii.TreeNode(val2);
					try
					{
						if (!val3)
						{
							continue;
						}
						IGrouping<string, VoiceEntry>[] array2 = (from v in grouping
							group v by v.Gender into g
							orderby GetGenderPriority(g.Key), g.First().GenderDisplayName
							select g).ToArray();
						foreach (IGrouping<string, VoiceEntry> grouping2 in array2)
						{
							string genderDisplayName = grouping2.First().GenderDisplayName;
							ImU8String val4 = new ImU8String(10, 3);
							val4.AppendFormatted<string>(genderDisplayName);
							val4.AppendLiteral("##gender_");
							val4.AppendFormatted<string>(grouping.Key);
							val4.AppendLiteral("_");
							val4.AppendFormatted<string>(grouping2.Key);
							TreeNodeDisposable val5 = ImRaii.TreeNode(val4);
							try
							{
								if (!val5)
								{
									continue;
								}
								foreach (VoiceEntry voice in from v in grouping2
									orderby v.FriendlyName, v.Value
									select v)
								{
									bool flag = voice.Value == config.Voice;
									if (ImGui.Selectable(ImU8String.op_Implicit(voice.FriendlyName + " (" + voice.LocaleDisplayName + ")"), flag, (ImGuiSelectableFlags)0, default(Vector2)))
									{
										_manager.UpdateConfig((EdgeTTSConfig c) =>
										{
											c.Voice = voice.Value;
										});
									}
									if (flag)
									{
										ImGui.SetItemDefaultFocus();
									}
								}
							}
							finally
							{
								val5.Dispose();
							}
						}
					}
					finally
					{
						val3.Dispose();
					}
				}
			}
		}
		finally
		{
			val.Dispose();
		}
		ImGui.NextColumn();
		ImGui.AlignTextToFramePadding();
		ImGui.Text(ImU8String.op_Implicit("测试文本"));
		ImGui.SameLine();
		if (ImGui.Button(ImU8String.op_Implicit("朗读"), default(Vector2)))
		{
			Task.Run(() => _manager.Speak(config.TestText));
		}
		string testText = config.TestText;
		ImGui.SetNextItemWidth(-1f);
		if (ImGui.InputText(ImU8String.op_Implicit("##TestTextInput"), ref testText, 1000, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
		{
			_manager.UpdateConfig((EdgeTTSConfig c) =>
			{
				c.TestText = testText;
			});
		}
		ImGui.Spacing();
		ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
		ImGui.TextWrapped(ImU8String.op_Implicit(testText));
		ImGui.PopTextWrapPos();
		ImGui.Spacing();
		ImGui.AlignTextToFramePadding();
		ImGui.Text(ImU8String.op_Implicit("语速:"));
		ImGui.SameLine();
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.7f);
		int speed = config.Speed;
		if (ImGui.SliderInt(ImU8String.op_Implicit("##SpeedSlider"), ref speed, 1, 200, default(ImU8String), (ImGuiSliderFlags)0))
		{
			_manager.UpdateConfig((EdgeTTSConfig c) =>
			{
				c.Speed = speed;
			});
		}
		ImGui.AlignTextToFramePadding();
		ImGui.Text(ImU8String.op_Implicit("语调:"));
		ImGui.SameLine();
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.7f);
		int pitch = config.Pitch;
		if (ImGui.SliderInt(ImU8String.op_Implicit("##PitchSlider"), ref pitch, 1, 200, default(ImU8String), (ImGuiSliderFlags)0))
		{
			_manager.UpdateConfig((EdgeTTSConfig c) =>
			{
				c.Pitch = pitch;
			});
		}
		ImGui.AlignTextToFramePadding();
		ImGui.Text(ImU8String.op_Implicit("音量:"));
		ImGui.SameLine();
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.7f);
		int volume = config.Volume;
		if (ImGui.SliderInt(ImU8String.op_Implicit("##VolumeSlider"), ref volume, 1, 100, default(ImU8String), (ImGuiSliderFlags)0))
		{
			_manager.UpdateConfig((EdgeTTSConfig c) =>
			{
				c.Volume = volume;
			});
		}
		ImGui.AlignTextToFramePadding();
		ImGui.Text(ImU8String.op_Implicit("输出设备:"));
		ImGui.SameLine();
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
		int num3 = devices.FindIndex((AudioDevice d) => d.ID == config.DeviceId);
		if (ImGui.BeginCombo(ImU8String.op_Implicit("##OutputDeviceCombo"), ImU8String.op_Implicit((num3 >= 0) ? devices[num3].Name : "默认设备"), (ImGuiComboFlags)0))
		{
			if (ImGui.Selectable(ImU8String.op_Implicit("默认设备"), num3 == -1, (ImGuiSelectableFlags)0, default(Vector2)))
			{
				_manager.UpdateConfig((EdgeTTSConfig c) =>
				{
					c.DeviceId = 0;
				});
			}
			int i;
			for (i = 0; i < devices.Count; i++)
			{
				if (ImGui.Selectable(ImU8String.op_Implicit(devices[i].Name), i == num3, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					_manager.UpdateConfig((EdgeTTSConfig c) =>
					{
						c.DeviceId = devices[i].ID;
					});
				}
			}
			ImGui.EndCombo();
		}
		ImGui.Spacing();
		ImGui.Separator();
		ImGui.Spacing();
		ImGui.Text(ImU8String.op_Implicit("文本替换规则"));
		if (ImGui.BeginTable(ImU8String.op_Implicit("TextReplacementTable"), 3, (ImGuiTableFlags)1921, default(Vector2), 0f))
		{
			ImGui.TableSetupColumn(ImU8String.op_Implicit(" 写作"), (ImGuiTableColumnFlags)0, 0f, 0u);
			ImGui.TableSetupColumn(ImU8String.op_Implicit(" 读作"), (ImGuiTableColumnFlags)0, 0f, 0u);
			ImGui.TableSetupColumn(ImU8String.op_Implicit(" 操作"), (ImGuiTableColumnFlags)0, 0f, 0u);
			ImGui.TableHeadersRow();
			int num4 = -1;
			for (int num5 = 0; num5 < config.TextReplacements.Count; num5++)
			{
				KeyValuePair<string, string> keyValuePair = config.TextReplacements.ElementAt(num5);
				string key = keyValuePair.Key;
				string value = keyValuePair.Value;
				ImGui.PushID((nint)num5);
				ImGui.TableNextRow();
				ImGui.TableNextColumn();
				ImGui.SetNextItemWidth(-1f);
				if (ImGui.InputText(ImU8String.op_Implicit("##From" + num5), ref key, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
				{
					Dictionary<string, string> newDict = new Dictionary<string, string>(config.TextReplacements);
					newDict.Remove(keyValuePair.Key);
					newDict[key] = value;
					_manager.UpdateConfig((EdgeTTSConfig c) =>
					{
						c.TextReplacements = newDict;
					});
				}
				ImGui.TableNextColumn();
				ImGui.SetNextItemWidth(-1f);
				if (ImGui.InputText(ImU8String.op_Implicit("##To" + num5), ref value, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
				{
					Dictionary<string, string> newDict2 = new Dictionary<string, string>(config.TextReplacements);
					newDict2[keyValuePair.Key] = value;
					_manager.UpdateConfig((EdgeTTSConfig c) =>
					{
						c.TextReplacements = newDict2;
					});
				}
				ImGui.TableNextColumn();
				if (ImGui.Button(ImU8String.op_Implicit("删除##" + num5), default(Vector2)))
				{
					num4 = num5;
				}
				ImGui.PopID();
			}
			ImGui.PushID(ImU8String.op_Implicit("new_rule"));
			ImGui.TableNextRow();
			ImGui.TableNextColumn();
			ImGui.SetNextItemWidth(-1f);
			ImGui.InputText(ImU8String.op_Implicit("##NewFrom"), ref _newRuleFrom, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			ImGui.TableNextColumn();
			ImGui.SetNextItemWidth(-1f);
			ImGui.InputText(ImU8String.op_Implicit("##NewTo"), ref _newRuleTo, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			ImGui.TableNextColumn();
			if (string.IsNullOrEmpty(_newRuleFrom))
			{
				ImGui.BeginDisabled();
				ImGui.Button(ImU8String.op_Implicit("添加"), default(Vector2));
				ImGui.EndDisabled();
			}
			else if (ImGui.Button(ImU8String.op_Implicit("添加"), default(Vector2)))
			{
				Dictionary<string, string> newDict3 = new Dictionary<string, string>(config.TextReplacements);
				newDict3[_newRuleFrom] = _newRuleTo;
				_manager.UpdateConfig((EdgeTTSConfig c) =>
				{
					c.TextReplacements = newDict3;
				});
				_newRuleFrom = "";
				_newRuleTo = "";
			}
			ImGui.PopID();
			ImGui.EndTable();
			if (num4 >= 0)
			{
				Dictionary<string, string> newDict4 = new Dictionary<string, string>(config.TextReplacements);
				newDict4.Remove(config.TextReplacements.ElementAt(num4).Key);
				_manager.UpdateConfig((EdgeTTSConfig c) =>
				{
					c.TextReplacements = newDict4;
				});
			}
		}
		ImGui.Spacing();
		ImGui.Separator();
		ImGui.Spacing();
		ImGui.AlignTextToFramePadding();
		ImGui.Text(ImU8String.op_Implicit("缓存文件夹:"));
		ImGui.SameLine();
		string currentCachePath = _manager.CurrentCachePath;
		ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 30f);
		ImGui.PushStyleColor((ImGuiCol)0, ImGui.GetColorU32((ImGuiCol)1));
		ImGui.InputText(ImU8String.op_Implicit("##CachePath"), ref currentCachePath, 1000, (ImGuiInputTextFlags)16384, (ImGuiInputTextCallbackDelegate)null);
		ImGui.PopStyleColor();
		ImGui.SameLine();
		if (ImGuiComponents.DisabledButton((FontAwesomeIcon)61563, (int?)null, (Vector4?)null, (Vector4?)null, (Vector4?)null, 0.5f))
		{
			_plugin.FileDialogManager.OpenFolderDialog("选择缓存文件夹", (Action<bool, string>)((bool success, string path) =>
			{
				if (success)
				{
					if (_shouldMigrateFiles)
					{
						_manager.MigrateCacheFiles(path);
					}
					_manager.UpdateConfig((EdgeTTSConfig c) =>
					{
						c.CustomCachePath = path;
					});
				}
			}), currentCachePath, false);
		}
		ImGui.AlignTextToFramePadding();
		ImGui.Checkbox(ImU8String.op_Implicit("迁移现有缓存文件"), ref _shouldMigrateFiles);
		ImGui.SameLine();
		ImGuiComponents.HelpMarker("选择新的缓存文件夹时，迁移现有缓存文件。");
		ImGui.Spacing();
		ImGui.Separator();
		ImGui.Spacing();
		if (ImGui.Button(ImU8String.op_Implicit("打开缓存文件夹"), default(Vector2)))
		{
			_manager.OpenCacheFolder();
		}
		ImGui.SameLine();
		if (ImGui.Button(ImU8String.op_Implicit("清理缓存"), default(Vector2)))
		{
			_manager.CleanupCache();
		}
		ImGui.Columns(1, default(ImU8String), true);
		static int GetGenderPriority(string gender)
		{
			if (gender == "Female")
			{
				return 0;
			}
			if (gender == "Male")
			{
				return 1;
			}
			return 2;
		}
		static int GetLanguagePriority(string languageCode)
		{
			return languageCode switch
			{
				"zh" => 0, 
				"ja" => 1, 
				"ko" => 2, 
				"en" => 3, 
				_ => 100, 
			};
		}
		static string GetPreferredLanguageFolderName(string languageCode, string fallbackDisplayName)
		{
			if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh")
			{
				return languageCode switch
				{
					"zh" => "中文", 
					"ja" => "日语", 
					"ko" => "韩语", 
					"en" => "英语", 
					_ => fallbackDisplayName, 
				};
			}
			return fallbackDisplayName;
		}
	}
}
