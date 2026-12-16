using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using AutoDuty.Configurations;
using AutoDuty.Data;
using AutoDuty.Helpers;
using AutoDuty.Managers;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility.Numerics;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.ImGuiMethods;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Newtonsoft.Json;
using Pictomancy;

namespace AutoDuty.Windows;

internal static class BuildTab
{
	public class ActionEditWindow : Window
	{
		private static readonly Enums.ActionTag[] ACTIONTAG_SELECTION = new Enums.ActionTag[5]
		{
			Enums.ActionTag.None,
			Enums.ActionTag.Synced,
			Enums.ActionTag.Unsynced,
			Enums.ActionTag.W2W,
			Enums.ActionTag.Treasure
		};

		private Classes.PathAction? action;

		private (string actionName, string actionHelp, string[] arguments) actionDefinition;

		public ActionEditWindow()
			: base("Add/Edit Action###AddActionUI")
		{
			//IL_0016: Unknown result type (might be due to invalid IL or missing references)
			//IL_0047: Unknown result type (might be due to invalid IL or missing references)
			((Window)this).Flags = (ImGuiWindowFlags)65;
			WindowSizeConstraints value = new WindowSizeConstraints();
			value.MinimumSize = new Vector2(10f, 10f);
			value.MaximumSize = new Vector2(float.MaxValue, float.MaxValue);
			((Window)this).SizeConstraints = value;
		}

		public void NewAction(Classes.PathAction newAction)
		{
			action = newAction;
			((Window)this).WindowName = "Add Action " + action.Name + "###AddActionUI";
			actionDefinition = AutoDuty.Plugin.actions.actionsList.FirstOrDefault(((string actionName, string actionHelp, string[] arguments) a) => a.actionName == action.Name);
			((Window)this).RequestFocus = true;
			((Window)this).IsOpen = true;
		}

		public ref Classes.PathAction EditAction(Classes.PathAction originalAction)
		{
			action = originalAction.JSONClone(ConfigurationMain.JsonSerializerSettings);
			((Window)this).WindowName = "Edit Action " + action.Name + "###AddActionUI";
			actionDefinition = AutoDuty.Plugin.actions.actionsList.FirstOrDefault(((string actionName, string actionHelp, string[] arguments) a) => a.actionName == action.Name);
			((Window)this).RequestFocus = true;
			((Window)this).IsOpen = true;
			return ref action;
		}

		public void Close()
		{
			action = null;
			((Window)this).IsOpen = false;
			((Window)this).RequestFocus = false;
			((Window)this).WindowName = "Add/Edit Action###AddActionUI";
		}

		public unsafe override void Draw()
		{
			//IL_014c: Unknown result type (might be due to invalid IL or missing references)
			//IL_01fa: Unknown result type (might be due to invalid IL or missing references)
			//IL_06c7: Unknown result type (might be due to invalid IL or missing references)
			//IL_06f6: Unknown result type (might be due to invalid IL or missing references)
			//IL_05a9: Unknown result type (might be due to invalid IL or missing references)
			//IL_0246: Unknown result type (might be due to invalid IL or missing references)
			//IL_0270: Unknown result type (might be due to invalid IL or missing references)
			//IL_0622: Unknown result type (might be due to invalid IL or missing references)
			//IL_063a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0640: Unknown result type (might be due to invalid IL or missing references)
			//IL_0653: Unknown result type (might be due to invalid IL or missing references)
			//IL_066b: Unknown result type (might be due to invalid IL or missing references)
			//IL_0671: Unknown result type (might be due to invalid IL or missing references)
			//IL_0684: Unknown result type (might be due to invalid IL or missing references)
			//IL_069c: Unknown result type (might be due to invalid IL or missing references)
			//IL_06a2: Unknown result type (might be due to invalid IL or missing references)
			//IL_0763: Unknown result type (might be due to invalid IL or missing references)
			//IL_0786: Unknown result type (might be due to invalid IL or missing references)
			//IL_02cd: Unknown result type (might be due to invalid IL or missing references)
			//IL_07cd: Unknown result type (might be due to invalid IL or missing references)
			//IL_0385: Unknown result type (might be due to invalid IL or missing references)
			//IL_08b5: Unknown result type (might be due to invalid IL or missing references)
			//IL_081a: Unknown result type (might be due to invalid IL or missing references)
			//IL_091f: Unknown result type (might be due to invalid IL or missing references)
			//IL_040a: Unknown result type (might be due to invalid IL or missing references)
			//IL_040f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0436: Unknown result type (might be due to invalid IL or missing references)
			//IL_0939: Unknown result type (might be due to invalid IL or missing references)
			//IL_0953: Unknown result type (might be due to invalid IL or missing references)
			//IL_049a: Unknown result type (might be due to invalid IL or missing references)
			//IL_0997: Unknown result type (might be due to invalid IL or missing references)
			//IL_052e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0548: Unknown result type (might be due to invalid IL or missing references)
			//IL_04f7: Unknown result type (might be due to invalid IL or missing references)
			if (action == null)
			{
				return;
			}
			DisabledDisposable val = ImRaii.Disabled(action.Arguments.Count == 0 && actionDefinition.arguments.Length != 0 && !_comment);
			try
			{
				if (ImGuiEx.ButtonWrapped(_addActionButton))
				{
					bool flag;
					switch (action.Name)
					{
					case "MoveToObject":
					case "Target":
					case "Interactable":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (flag)
					{
						if (uint.TryParse(action.Arguments[0], out var _))
						{
							AddAction();
							return;
						}
						MainWindow.ShowPopup(Loc.Get("BuildTab.ErrorTitle"), Loc.Get("BuildTab.DataIdError", action.Name), nested: true);
					}
					else
					{
						AddAction();
					}
					return;
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			ImGui.SameLine();
			val = ImRaii.Disabled(_buildListSelected < 0);
			try
			{
				if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.Delete")))
				{
					_deleteItem = true;
					_deleteItemIndex = _buildListSelected;
					ClearAll();
				}
				ImGui.SameLine();
				if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.CopyToClipboard")))
				{
					ImGui.SetClipboardText(ImU8String.op_Implicit(action.ToCustomString()));
				}
				if (AutoDuty.Plugin.isDev)
				{
					ImGui.SameLine();
					DisabledDisposable val2 = ImRaii.Disabled(!Player.Available);
					try
					{
						if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.TeleportTo")))
						{
							((GameObject)Player.GameObject).SetPosition(action.Position.X, action.Position.Y, action.Position.Z);
						}
					}
					finally
					{
						((IDisposable)val2)?.Dispose();
					}
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			ImGui.SameLine(ImGui.GetContentRegionAvail().X - 10f.Scale());
			if (ImGui.Button(ImU8String.op_Implicit("X"), default(Vector2)))
			{
				Close();
				return;
			}
			if (actionDefinition.arguments.Length != 0 && !_comment)
			{
				ImGui.AlignTextToFramePadding();
				ImGui.TextColored(ref _argumentTextColor, ImU8String.op_Implicit(Loc.Get("BuildTab.Arguments")));
				ImGui.SameLine();
				float cursorPosX = ImGui.GetCursorPosX();
				if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.Plus") + "##AddArgument"), default(Vector2)))
				{
					action.Arguments.Add(string.Empty);
				}
				for (int i = 0; i < action.Arguments.Count; i++)
				{
					ImGui.PushID((nint)i);
					val = ImRaii.Disabled(i <= 0);
					try
					{
						if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.Up") + "##MoveUp"), default(Vector2)))
						{
							List<string> arguments = action.Arguments;
							int index = i;
							List<string> arguments2 = action.Arguments;
							int index2 = i - 1;
							string value = action.Arguments[i - 1];
							string value2 = action.Arguments[i];
							arguments[index] = value;
							arguments2[index2] = value2;
						}
					}
					finally
					{
						((IDisposable)val)?.Dispose();
					}
					ImGui.SameLine();
					val = ImRaii.Disabled(i >= action.Arguments.Count - 1);
					try
					{
						if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.Down") + "##MoveDown"), default(Vector2)))
						{
							List<string> arguments = action.Arguments;
							int index2 = i;
							List<string> arguments3 = action.Arguments;
							int index = i + 1;
							string value2 = action.Arguments[i + 1];
							string value = action.Arguments[i];
							arguments[index2] = value2;
							arguments3[index] = value;
						}
					}
					finally
					{
						((IDisposable)val)?.Dispose();
					}
					ImGui.SameLine();
					ImGuiIOPtr iO = ImGui.GetIO();
					val = ImRaii.Disabled(!iO.KeyCtrl);
					try
					{
						if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.Remove") + "##RemoveArgument"), default(Vector2)))
						{
							action.Arguments.RemoveAt(i);
							i--;
							if (i == -1)
							{
								return;
							}
						}
					}
					finally
					{
						((IDisposable)val)?.Dispose();
					}
					ImGui.SameLine();
					ImGui.SetCursorPosX(cursorPosX);
					if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.Plus") + "##AddArgument"), default(Vector2)))
					{
						action.Arguments.Insert(i + 1, string.Empty);
					}
					ImGui.SameLine();
					if (actionDefinition.arguments.Length > i)
					{
						ImGui.SameLine();
						ImGui.TextColored(ref _argumentTextColor, ImU8String.op_Implicit(actionDefinition.arguments[i]));
						ImGui.SameLine();
					}
					ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
					string value3 = action.Arguments[i];
					ImU8String val3 = new ImU8String(10, 1);
					val3.AppendLiteral("##Argument");
					val3.AppendFormatted<int>(i);
					if (ImGui.InputText(val3, ref value3, 200, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null))
					{
						action.Arguments[i] = value3;
					}
					ImGui.PopID();
				}
				ImGui.Spacing();
			}
			ImU8String val5;
			if (!_comment)
			{
				if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.Position")), default(Vector2)))
				{
					action.Position = (((action.Position - Player.Position).LengthSquared() <= 0.1f) ? Vector3.Zero : Player.Position);
				}
				ImGui.SameLine();
				ImGui.PushItemWidth(145f * ImGuiHelpers.GlobalScale);
				Vector3 position = action.Position;
				ImU8String val4 = ImU8String.op_Implicit("X##PositionX");
				ref float x = ref position.X;
				val5 = default;
				ImGui.InputFloat(val4, ref x, 0.1f, 1f, val5, (ImGuiInputTextFlags)0);
				ImGui.SameLine();
				ImU8String val6 = ImU8String.op_Implicit("Y##PositionY");
				ref float y = ref position.Y;
				val5 = default;
				ImGui.InputFloat(val6, ref y, 0.1f, 1f, val5, (ImGuiInputTextFlags)0);
				ImGui.SameLine();
				ImU8String val7 = ImU8String.op_Implicit("Z##PositionZ");
				ref float z = ref position.Z;
				val5 = default;
				ImGui.InputFloat(val7, ref z, 0.1f, 1f, val5, (ImGuiInputTextFlags)0);
				action.Position = position;
			}
			ImGui.AlignTextToFramePadding();
			ImGui.Text(ImU8String.op_Implicit(Loc.Get("BuildTab.Note")));
			ImGui.SameLine();
			ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
			string note = action.Note;
			ImGui.InputText(ImU8String.op_Implicit("##Note"), ref note, 200, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
			action.Note = note;
			val = ImRaii.Disabled(action.Tag.HasAnyFlag(Enums.ActionTag.Comment, Enums.ActionTag.Revival) || action.Name == "TreasureCoffer");
			try
			{
				ImGui.AlignTextToFramePadding();
				ImGui.Text(ImU8String.op_Implicit(Loc.Get("BuildTab.Tag")));
				ImGui.SameLine();
				ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
				if (ImGui.BeginCombo(ImU8String.op_Implicit("##TagSelection"), ImU8String.op_Implicit(action.Tag.HasAnyFlag(Enums.ActionTag.None, Enums.ActionTag.Synced, Enums.ActionTag.Unsynced) ? action.Tag.ToCustomString() : Enums.ActionTag.None.ToCustomString()), (ImGuiComboFlags)0))
				{
					Enums.ActionTag[] aCTIONTAG_SELECTION = ACTIONTAG_SELECTION;
					foreach (Enums.ActionTag actionTag in aCTIONTAG_SELECTION)
					{
						bool flag2 = action.Tag.HasFlag(actionTag);
						if (ImGui.Selectable(ImU8String.op_Implicit(actionTag.ToCustomString()), flag2, (ImGuiSelectableFlags)0, default(Vector2)))
						{
							if (flag2)
							{
								action.Tag &= ~actionTag;
							}
							else
							{
								action.Tag |= actionTag;
							}
						}
					}
					ImGui.EndCombo();
				}
			}
			finally
			{
				((IDisposable)val)?.Dispose();
			}
			if (_comment)
			{
				return;
			}
			bool flag3 = action.Flags.HasFlag(Enums.PathActionFlags.NoPartyCoherency);
			if (ImGui.Checkbox(ImU8String.op_Implicit(Loc.Get("BuildTab.NoPartyCoherency")), ref flag3))
			{
				if (flag3)
				{
					action.Flags = (action.Flags |= Enums.PathActionFlags.NoPartyCoherency);
				}
				else
				{
					action.Flags = (action.Flags &= ~Enums.PathActionFlags.NoPartyCoherency);
				}
			}
			ImGui.Separator();
			ImGui.Text(ImU8String.op_Implicit(Loc.Get("BuildTab.Conditions")));
			int num = -1;
			for (int j = 0; j < action.Conditions.Count; j++)
			{
				val5 = new ImU8String(19, 1);
				val5.AppendLiteral("BuildTab_Condition_");
				val5.AppendFormatted<int>(j);
				IdDisposable val8 = ImRaii.PushId(val5, true);
				try
				{
					PathActionCondition pathActionCondition = action.Conditions[j];
					if (ImGuiComponents.IconButton((FontAwesomeIcon)62189))
					{
						num = j;
					}
					ImGui.SameLine();
					ImGui.AlignTextToFramePadding();
					ImGui.Text(ImU8String.op_Implicit(pathActionCondition.ParseKey.ToLocalizedString()));
					ImGui.SameLine();
					float cursorPosX2 = ImGui.GetCursorPosX();
					ImGui.Indent(cursorPosX2);
					pathActionCondition.DrawConfig();
					ImGui.Unindent(cursorPosX2);
					ImGui.Separator();
				}
				finally
				{
					((IDisposable)val8)?.Dispose();
				}
			}
			if (num >= 0)
			{
				action.Conditions.RemoveAt(num);
			}
			PathActionCondition pathActionCondition2 = PathActionCondition.ConditionSelection();
			if (pathActionCondition2 != null)
			{
				action.Conditions.Add(pathActionCondition2);
			}
		}

		public void DrawHelper(PctDrawList drawList)
		{
			if (!((Window)this).IsOpen)
			{
				return;
			}
			Classes.PathAction? pathAction = action;
			if (pathAction == null || !(pathAction.Position.LengthSquared() > 0.1f))
			{
				return;
			}
			drawList.AddCircle(action.Position, 1.25f, uint.MaxValue);
			drawList.AddText(action.Position + Vector3.UnitZ * 1.1f, uint.MaxValue, Loc.Get("BuildTab.PlusZ"));
			drawList.AddText(action.Position + Vector3.UnitZ * -1.1f, uint.MaxValue, Loc.Get("BuildTab.MinusZ"));
			drawList.AddText(action.Position + Vector3.UnitX * 1.1f, uint.MaxValue, Loc.Get("BuildTab.PlusX"));
			drawList.AddText(action.Position + Vector3.UnitX * -1.1f, uint.MaxValue, Loc.Get("BuildTab.MinusX"));
			if (PlayerHelper.IsValid)
			{
				float y = Player.Position.Y;
				float x = action.Position.Y - y;
				Vector3 vector = VectorExtensions.WithY(action.Position, y);
				if (MathF.Abs(x) > 0.1f)
				{
					drawList.AddText(action.Position + Vector3.UnitY * MathF.Sign(x), uint.MaxValue, Loc.Get("BuildTab.YDiff") + x.ToString("F3", CultureInfo.CurrentCulture));
					drawList.PathLineTo(action.Position);
					drawList.PathLineTo(vector);
					drawList.PathStroke(uint.MaxValue);
				}
				float x2 = Player.Position.X;
				float x3 = action.Position.X - x2;
				if (MathF.Abs(x3) > 0.1f)
				{
					drawList.AddText(vector + Vector3.UnitY / 2f + Vector3.UnitX * MathF.Sign(x3) * -1f, uint.MaxValue, Loc.Get("BuildTab.XDiff") + x.ToString("F3", CultureInfo.CurrentCulture));
					drawList.PathLineTo(vector);
					drawList.PathLineTo(VectorExtensions.WithX(vector, x2));
					drawList.PathStroke(uint.MaxValue);
				}
				float z = Player.Position.Z;
				float x4 = action.Position.Z - z;
				if (MathF.Abs(x4) > 0.1f)
				{
					drawList.AddText(vector + Vector3.UnitY / 2f + Vector3.UnitZ * MathF.Sign(x4) * -1f, uint.MaxValue, Loc.Get("BuildTab.ZDiff") + x4.ToString("F3", CultureInfo.CurrentCulture));
					drawList.PathLineTo(vector);
					drawList.PathLineTo(VectorExtensions.WithZ(vector, z));
					drawList.PathStroke(uint.MaxValue);
				}
				Vector3 value = action.Position - Player.Position;
				float x5 = value.Length();
				if (MathF.Abs(x5) > 0.1f)
				{
					drawList.PathLineTo(action.Position);
					drawList.PathLineTo(Player.Position);
					drawList.PathStroke(uint.MaxValue);
					drawList.AddText(action.Position - Vector3.Normalize(value), 4278255360u, Loc.Get("BuildTab.Diff") + x5.ToString("F3", CultureInfo.CurrentCulture));
				}
			}
			drawList.PathLineTo(action.Position - Vector3.UnitX);
			drawList.PathLineTo(action.Position + Vector3.UnitX);
			drawList.PathStroke(uint.MaxValue);
			drawList.PathLineTo(action.Position - Vector3.UnitZ);
			drawList.PathLineTo(action.Position + Vector3.UnitZ);
			drawList.PathStroke(uint.MaxValue);
		}
	}

	private static bool _scrollBottom = false;

	private static string _changelog = string.Empty;

	private static Classes.PathAction? _action = null;

	private static string _actionText = string.Empty;

	private static int _buildListSelected = -1;

	private static string _addActionButton = Loc.Get("BuildTab.Add");

	private static bool _dragDrop = false;

	private static bool _comment = false;

	private static Vector4 _argumentTextColor = new Vector4(1f, 1f, 1f, 1f);

	private static bool _deleteItem = false;

	private static int _deleteItemIndex = -1;

	private static bool _duplicateItem = false;

	private static int _duplicateItemIndex = -1;

	private static ActionEditWindow ActionWindow
	{
		get
		{
			if (field == null)
			{
				AutoDuty.Plugin.windowSystem.AddWindow((IWindow)(object)(field = new ActionEditWindow()));
			}
			return field;
		}
	}

	internal static void DrawBuildTab()
	{
		MainWindow.SetCurrentTabName("BuildTab");
		DisabledDisposable val = ImRaii.Disabled(AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Navigating) || AutoDuty.Plugin.States.HasFlag(Enums.PluginState.Looping));
		try
		{
			if (AutoDuty.InDungeon)
			{
				DrawPathElements();
				DrawSeperator();
				DrawButtons();
				DrawSeperator();
			}
			DrawBuildList();
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static void DrawSeperator()
	{
		ImGui.Spacing();
		ImGui.Separator();
		ImGui.Spacing();
	}

	private static void DrawPathElements()
	{
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_00cd: Unknown result type (might be due to invalid IL or missing references)
		//IL_010e: Unknown result type (might be due to invalid IL or missing references)
		//IL_013c: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c4: Unknown result type (might be due to invalid IL or missing references)
		//IL_01dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_0200: Unknown result type (might be due to invalid IL or missing references)
		DisabledDisposable val = ImRaii.Disabled(!AutoDuty.InDungeon || AutoDuty.Plugin.Stage > Enums.Stage.Stopped || !Player.Available);
		try
		{
			ImGui.Text(ImU8String.op_Implicit(Loc.Get("BuildTab.BuildPath", Svc.ClientState.TerritoryType, ContentHelper.DictionaryContent.TryGetValue(Svc.ClientState.TerritoryType, out Classes.Content value) ? value.Name : TerritoryName.GetTerritoryName(Svc.ClientState.TerritoryType))));
			ImGui.AlignTextToFramePadding();
			string text = $"({Svc.ClientState.TerritoryType}) ";
			ImGui.Text(ImU8String.op_Implicit(text));
			ImGui.SameLine();
			string text2 = Path.GetFileName(AutoDuty.Plugin.pathFile).Replace(text, string.Empty).Replace(".json", string.Empty);
			string value2 = text2;
			Vector2 vector = ImGui.CalcTextSize(ImU8String.op_Implicit(".json"), false, -1f);
			ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - vector.Length());
			if (ImGui.InputText(ImU8String.op_Implicit("##BuildPathFileName"), ref text2, 100, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null) && !text2.Equals(value2))
			{
				AutoDuty.Plugin.pathFile = $"{AutoDuty.Plugin.pathsDirectory.FullName}{Path.DirectorySeparatorChar}{text}{text2}.json";
			}
			ImGui.SameLine(0f);
			ImGui.Text(ImU8String.op_Implicit(Loc.Get("BuildTab.JsonExtension")));
			ImGui.AlignTextToFramePadding();
			ImGui.Text(ImU8String.op_Implicit(Loc.Get("BuildTab.Changelog")));
			ImGui.SameLine();
			ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
			ImGui.InputText(ImU8String.op_Implicit("##Changelog"), ref _changelog, 200, (ImGuiInputTextFlags)0, (ImGuiInputTextCallbackDelegate)null);
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private static void DrawButtons()
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ef: Unknown result type (might be due to invalid IL or missing references)
		if (ImGui.Button(ImU8String.op_Implicit(Loc.Get("BuildTab.AddPos")), default(Vector2)))
		{
			_scrollBottom = true;
			AutoDuty.Plugin.Actions.Add(new Classes.PathAction
			{
				Name = "MoveTo",
				Position = Player.Position
			});
		}
		ImGui.SameLine(0f, 5f);
		ImGuiComponents.HelpMarker(Loc.Get("BuildTab.AddPosTooltip"));
		if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.AddAction")))
		{
			ImGui.OpenPopup(ImU8String.op_Implicit("AddActionPopup"), (ImGuiPopupFlags)0);
		}
		ImGuiComponents.HelpMarker(Loc.Get("BuildTab.AddActionTooltip"));
		if (ImGui.BeginPopup(ImU8String.op_Implicit("AddActionPopup"), (ImGuiWindowFlags)0))
		{
			foreach (var actions in AutoDuty.Plugin.actions.actionsList)
			{
				if (actions.actionName == "MoveTo")
				{
					continue;
				}
				if (ImGui.Selectable(ImU8String.op_Implicit(actions.actionName), false, (ImGuiSelectableFlags)0, default(Vector2)))
				{
					_buildListSelected = -1;
					_actionText = actions.actionName;
					_addActionButton = Loc.Get("BuildTab.Add");
					_comment = actions.actionName.Equals("<-- Comment -->", StringComparison.InvariantCultureIgnoreCase);
					_action = new Classes.PathAction
					{
						Name = _actionText
					};
					switch (actions.actionName)
					{
					case "<-- Comment -->":
						_action.Tag = Enums.ActionTag.Comment;
						_action.Position = Vector3.Zero;
						break;
					case "Revival":
						_action.Tag = Enums.ActionTag.Revival;
						_action.Position = Vector3.Zero;
						break;
					case "TreasureCoffer":
						_action.Tag = Enums.ActionTag.Treasure;
						break;
					case "ExitDuty":
						_action.Position = Vector3.Zero;
						break;
					case "SelectYesno":
					{
						Classes.PathAction? action = _action;
						int num = 1;
						List<string> list = new List<string>(num);
						CollectionsMarshal.SetCount(list, num);
						CollectionsMarshal.AsSpan(list)[0] = "Yes";
						action.Arguments = list;
						break;
					}
					case "Interactable":
					case "MoveToObject":
					case "Target":
					{
						IPlayerCharacter? val3 = Player.Object;
						IGameObject val4 = ((val3 != null) ? ((IGameObject)val3).TargetObject : null);
						IGameObject val5 = (val4 ?? null) ?? AutoDuty.ClosestObject;
						Classes.PathAction? action2 = _action;
						int num = 1;
						List<string> list2 = new List<string>(num);
						CollectionsMarshal.SetCount(list2, num);
						CollectionsMarshal.AsSpan(list2)[0] = ((val5 != null) ? $"{val5.BaseId}" : string.Empty);
						action2.Arguments = list2;
						_action.Note = ((val5 != null) ? val5.Name.GetText() : string.Empty);
						break;
					}
					case "Boss":
					{
						IPlayerCharacter? val = Player.Object;
						IGameObject val2 = ((val != null) ? ((IGameObject)val).TargetObject : null);
						_action.Note = ((val2 != null) ? val2.Name.GetText() : string.Empty);
						break;
					}
					}
					ActionWindow.NewAction(_action);
				}
				ImGuiComponents.HelpMarker(actions.actionHelp);
			}
			ImGui.EndPopup();
		}
		ImGui.SameLine(0f, 5f);
		if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.ClearPath")))
		{
			AutoDuty.Plugin.Actions.Clear();
			ClearAll();
		}
		ImGuiComponents.HelpMarker(Loc.Get("BuildTab.ClearPathTooltip"));
		ImGui.SameLine(0f, 5f);
		if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.SavePath")))
		{
			try
			{
				if (AutoDuty.Plugin.Actions.Count < 1)
				{
					Svc.Log.Error(Loc.Get("BuildTab.SavePathError"), Array.Empty<object>());
					return;
				}
				Svc.Log.Info(Loc.Get("BuildTab.SavingPath", AutoDuty.Plugin.pathFile), Array.Empty<object>());
				Classes.PathFile pathFile = null;
				if (ContentPathsManager.DictionaryPaths.TryGetValue(Svc.ClientState.TerritoryType, out ContentPathsManager.ContentPathContainer value))
				{
					ContentPathsManager.DutyPath dutyPath = value.Paths.FirstOrDefault((ContentPathsManager.DutyPath dp) => dp.FilePath == AutoDuty.Plugin.pathFile);
					if (dutyPath != null)
					{
						pathFile = dutyPath.PathFile;
						if (pathFile.Meta.LastUpdatedVersion < AutoDuty.Plugin.Version || _changelog.Length > 0)
						{
							pathFile.Meta.Changelog.Add(new Classes.PathFileChangelogEntry
							{
								Version = AutoDuty.Plugin.Version,
								Change = _changelog
							});
							_changelog = string.Empty;
						}
					}
				}
				if (pathFile == null)
				{
					pathFile = new Classes.PathFile();
				}
				pathFile.Actions = AutoDuty.Plugin.Actions.ToList();
				string contents = JsonConvert.SerializeObject((object)pathFile, ConfigurationMain.JsonSerializerSettings);
				File.WriteAllText(AutoDuty.Plugin.pathFile, contents);
				AutoDuty.Plugin.currentPath = 0;
			}
			catch (Exception ex)
			{
				Svc.Log.Error(ex.ToString(), Array.Empty<object>());
			}
		}
		ImGuiComponents.HelpMarker(Loc.Get("BuildTab.SavePathTooltip"));
		ImGui.SameLine(0f, 5f);
		if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.LoadPath")))
		{
			AutoDuty.Plugin.LoadPath();
			ClearAll();
		}
		ImGuiComponents.HelpMarker(Loc.Get("BuildTab.LoadPathTooltip"));
		ImGui.SameLine(0f, 5f);
		EnabledDisposable val6 = ImRaii.Enabled();
		try
		{
			DisabledDisposable val7 = ImRaii.Disabled(AutoDuty.Plugin.pathFile.IsNullOrEmpty());
			try
			{
				if (ImGuiEx.ButtonWrapped(Loc.Get("BuildTab.OpenFile")))
				{
					Process.Start("explorer", AutoDuty.Plugin.pathFile ?? string.Empty);
				}
			}
			finally
			{
				((IDisposable)val7)?.Dispose();
			}
		}
		finally
		{
			((IDisposable)val6)?.Dispose();
		}
	}

	private static void DrawBuildList()
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_010c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0299: Unknown result type (might be due to invalid IL or missing references)
		if (!ImGui.BeginListBox(ImU8String.op_Implicit("##BuildList"), new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetContentRegionAvail().Y)))
		{
			return;
		}
		try
		{
			if (AutoDuty.InDungeon)
			{
				int? num = null;
				int? num2 = null;
				foreach (var item in AutoDuty.Plugin.Actions.Select((Classes.PathAction item, int index) => (Value: item, Index: index)))
				{
					Vector4 vector = (item.Value.Name.StartsWith("<--", StringComparison.InvariantCultureIgnoreCase) ? new Vector4(0f, 255f, 0f, 1f) : new Vector4(255f, 255f, 255f, 1f));
					ImGui.PushStyleColor((ImGuiCol)0, vector);
					ImU8String val = new ImU8String(9, 2);
					val.AppendFormatted<int>(item.Index);
					val.AppendLiteral(": ###Text");
					val.AppendFormatted<int>(item.Index);
					if (ImGui.Selectable(val, item.Index == _buildListSelected, (ImGuiSelectableFlags)0, default(Vector2)))
					{
						if (_buildListSelected == item.Index)
						{
							ClearAll();
						}
						else
						{
							_comment = item.Value.Name.Equals("<-- Comment -->", StringComparison.InvariantCultureIgnoreCase);
							_actionText = item.Value.Name;
							_buildListSelected = item.Index;
							_addActionButton = Loc.Get("BuildTab.Modify");
							_action = ActionWindow.EditAction(item.Value);
						}
					}
					if (ImGui.IsItemClicked((ImGuiMouseButton)1))
					{
						_deleteItem = true;
						_deleteItemIndex = item.Index;
					}
					if (ImGui.IsItemClicked((ImGuiMouseButton)2))
					{
						_duplicateItem = true;
						_duplicateItemIndex = item.Index;
					}
					if (ImGui.IsItemActive() && !ImGui.IsItemHovered() && !_dragDrop)
					{
						_buildListSelected = item.Index;
					}
					if (_buildListSelected == item.Index && ImGui.IsMouseDown((ImGuiMouseButton)0) && !((Window)ActionWindow).IsOpen)
					{
						float y = ImGui.GetMouseDragDelta((ImGuiMouseButton)0).Y;
						if (MathF.Abs(y) > ImGui.GetTextLineHeight())
						{
							_dragDrop = true;
							num = item.Index;
							num2 = item.Index + ((!(y < 0f)) ? 1 : (-1));
						}
					}
					foreach (var item2 in item.Value.GetCustomText(item.Index))
					{
						var (vector2, text) = item2;
						ImGui.SameLine(0f, 0f);
						ImGui.TextColored(ref vector2, ImU8String.op_Implicit(text));
					}
					ImGui.PopStyleColor();
				}
				if (num.HasValue && num2.HasValue && num2.GetValueOrDefault() >= 0 && num2 < AutoDuty.Plugin.Actions.Count)
				{
					List<Classes.PathAction> actions = AutoDuty.Plugin.Actions;
					int value = num2.Value;
					List<Classes.PathAction> actions2 = AutoDuty.Plugin.Actions;
					int value2 = num.Value;
					Classes.PathAction value3 = AutoDuty.Plugin.Actions[num.Value];
					Classes.PathAction value4 = AutoDuty.Plugin.Actions[num2.Value];
					actions[value] = value3;
					actions2[value2] = value4;
					_buildListSelected = num2.Value;
					ImGui.ResetMouseDragDelta();
				}
				else if (!ImGui.IsMouseDown((ImGuiMouseButton)0) && !((Window)ActionWindow).IsOpen)
				{
					_dragDrop = false;
					_buildListSelected = -1;
				}
				if (_deleteItem)
				{
					AutoDuty.Plugin.Actions.RemoveAt(_deleteItemIndex);
					_deleteItemIndex = -1;
					_deleteItem = false;
				}
				if (_duplicateItem)
				{
					Classes.PathAction pathAction = AutoDuty.Plugin.Actions[_duplicateItemIndex].JSONClone(ConfigurationMain.JsonSerializerSettings);
					if (pathAction != null)
					{
						AutoDuty.Plugin.Actions.Insert(_duplicateItemIndex, pathAction);
					}
					_duplicateItem = false;
				}
			}
			else
			{
				ImGuiEx.TextWrapped(new Vector4(0f, 1f, 0f, 1f), Loc.Get("BuildTab.NotInDungeonMessage"));
			}
		}
		catch (Exception ex)
		{
			Svc.Log.Error(ex.ToString(), Array.Empty<object>());
		}
		if (_scrollBottom)
		{
			ImGui.SetScrollHereY(1f);
			_scrollBottom = false;
		}
		ImGui.EndListBox();
	}

	private static void ClearAll()
	{
		_actionText = string.Empty;
		_addActionButton = Loc.Get("BuildTab.Add");
		_buildListSelected = -1;
		_action = null;
		_comment = false;
	}

	private static void AddAction()
	{
		if (_action == null)
		{
			return;
		}
		if (_comment)
		{
			_action.Position = Vector3.Zero;
			if (!_action.Note.StartsWith("<--") && !_action.Note.EndsWith("-->"))
			{
				_action.Note = "<-- " + _action.Note + " -->";
			}
		}
		if (_buildListSelected == -1)
		{
			AutoDuty.Plugin.Actions.Add(_action);
			_scrollBottom = true;
		}
		else
		{
			AutoDuty.Plugin.Actions[_buildListSelected] = _action;
		}
		ActionWindow.Close();
		ClearAll();
	}

	public static void DrawHelper(PctDrawList drawList)
	{
		ActionWindow.DrawHelper(drawList);
	}
}
