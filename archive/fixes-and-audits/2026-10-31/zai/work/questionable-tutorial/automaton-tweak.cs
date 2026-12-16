using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ComplexTweaks.Attributes;
using ComplexTweaks.Attributes.Config;
using ComplexTweaks.IPC;
using ComplexTweaks.Services;
using ComplexTweaks.Utilities;
using ComplexTweaks.Utilities.Extensions;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Hooking;
using Dalamud.Hooking.Internal.Verification;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility.Signatures;
using ECommons;
using ECommons.Automation.NeoTaskManager;
using ECommons.EzHookManager;
using ECommons.Logging;
using ECommons.SimpleGui;
using clib.Extensions;
using clib.Services;

namespace ComplexTweaks.TweakSystem;

public abstract class Tweak : ITweak, IDisposable
{
	protected TaskManager TaskManager;

	protected Window? _window;

	public Type CachedType { get; init; }

	public string InternalName { get; init; }

	public IncompatibilityWarningAttribute[] IncompatibilityWarnings { get; init; }

	public BaseIPC[] Requirements { get; }

	public abstract string Name { get; }

	public abstract string Description { get; }

	public bool IsDebug { get; }

	public bool Outdated { get; protected set; }

	public bool Ready { get; protected set; }

	public bool Enabled { get; protected set; }

	public bool Disabled { get; protected set; }

	public string? DisabledReason { get; protected set; }

	public (uint Min, uint Max) RequiredClientStructsVersion { get; protected set; }

	protected Type? CachedConfigType { get; set; }

	protected Type? CachedWindowType { get; set; }

	protected IEnumerable<MethodInfo> CommandHandlers => from mi in CachedType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
		where mi.GetCustomAttribute<CommandHandlerAttribute>() != null
		select mi;

	internal Type? CachedConfigTypeInternal => CachedConfigType;

	private bool Disposed { get; set; }

	internal Exception? LastInternalException { get; set; }

	protected IEnumerable<PropertyInfo> Hooks => from prop in CachedType.GetProperties(BindingFlags.Instance | BindingFlags.NonPublic)
		where prop.PropertyType.IsGenericType && prop.PropertyType.GetGenericTypeDefinition() == typeof(Hook<>)
		select prop;

	protected IEnumerable<FieldInfo> EzHooks => from f in CachedType.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
		where f.FieldType.IsGenericType && f.FieldType?.GetGenericTypeDefinition() == typeof(EzHook<>)
		select f;

	public Tweak()
	{
		//IL_0147: Expected Obj, but got Unknown
		//IL_016d: Expected Obj, but got Unknown
		CachedType = GetType();
		InternalName = CachedType.Name;
		IncompatibilityWarnings = CachedType.GetCustomAttributes<IncompatibilityWarningAttribute>().ToArray();
		TweakAttribute customAttribute = CachedType.GetCustomAttribute<TweakAttribute>();
		Outdated = customAttribute?.Outdated ?? false;
		Disabled = customAttribute?.Disabled ?? false;
		DisabledReason = customAttribute?.DisabledReason;
		IsDebug = customAttribute?.Debug ?? false;
		Requirements = Service.IPC.GetMany((from id in CachedType.GetCustomAttributes<RequiresAttribute>().SelectMany((RequiresAttribute r) => EnumExtensions.get_Flags(r.Id))
			where id != Ipc.None
			select id).Distinct().ToArray());
		RequiredClientStructsVersion = (Min: CachedType.GetCustomAttribute<RequiresClientStructsAttribute>()?.MinVersion ?? 0, Max: (uint)(((int?)CachedType.GetCustomAttribute<RequiresClientStructsAttribute>()?.MaxVersion) ?? (-1)));
		try
		{
			EzSignatureHelper.Initialize(this);
			Svc.Hook.InitializeFromAttributes((object)this);
		}
		catch (SignatureException ex)
		{
			SignatureException ex2 = ex;
			Error((Exception)(object)ex2, "SignatureException, flagging as outdated");
			Outdated = true;
			LastInternalException = (Exception?)(object)ex2;
			return;
		}
		try
		{
			SetupHooks();
		}
		catch (HookVerificationException ex3)
		{
			HookVerificationException ex4 = ex3;
			Error((Exception)(object)ex4, "HookVerificationException, flagging as outdated");
			Outdated = true;
			LastInternalException = (Exception?)(object)ex4;
			return;
		}
		catch (Exception ex5)
		{
			Error(ex5, "Unexpected error during SetupHooks");
			LastInternalException = ex5;
			return;
		}
		TaskManager = new TaskManager();
		Ready = true;
	}

	protected virtual object? GetConfigObject()
	{
		return null;
	}

	public TConfig? GetConfig<TConfig>() where TConfig : class
	{
		if (CachedConfigType == typeof(TConfig) && GetConfigObject() is TConfig result)
		{
			return result;
		}
		return null;
	}

	protected TWindow? Window<TWindow>() where TWindow : Window
	{
		Window? window = _window;
		TWindow val = (TWindow)(object)((window is TWindow) ? window : null);
		if (val == null)
		{
			return EzConfigGui.GetWindow<TWindow>();
		}
		return val;
	}

	public virtual void SetupAddressHooks()
	{
	}

	public virtual void SetupVTableHooks()
	{
	}

	public virtual void SetupHooks()
	{
	}

	public virtual void Enable()
	{
	}

	public virtual void Disable()
	{
	}

	public virtual void Dispose()
	{
	}

	public virtual void DrawConfig()
	{
		//IL_010c: Unknown result type (might be due to invalid IL or missing references)
		object configObject = GetConfigObject();
		if (CachedConfigType != null && configObject != null)
		{
			IEnumerable<(FieldInfo, BaseConfigAttribute)> enumerable = (from fieldInfo in CachedConfigType.GetFields()
				select (FieldInfo: fieldInfo, Attribute: fieldInfo.GetCustomAttribute<BaseConfigAttribute>()) into tuple
				where tuple.Attribute != null
				select tuple).Cast<(FieldInfo, BaseConfigAttribute)>();
			if (enumerable.Any())
			{
				ComplexTweaks.Utilities.Extensions.ImGuiExtensions.DrawSection("Configuration");
				foreach (var item3 in enumerable)
				{
					FieldInfo item = item3.Item1;
					BaseConfigAttribute item2 = item3.Item2;
					bool flag = !string.IsNullOrEmpty(item2.DependsOn);
					bool flag2 = flag && (bool?)CachedConfigType.GetField(item2.DependsOn)?.GetValue(configObject) == false;
					IdDisposable val = ImRaii.PushId(ImU8String.op_Implicit(item.Name), true);
					try
					{
						IndentDisposable val2 = ComplexTweaks.Utilities.Extensions.ImGuiExtensions.ConfigIndent(flag);
						try
						{
							DisabledDisposable val3 = ImRaii.Disabled(flag2);
							try
							{
								item2.Draw(this, configObject, item);
							}
							finally
							{
								((IDisposable)val3)?.Dispose();
							}
						}
						finally
						{
							((IDisposable)val2)?.Dispose();
						}
					}
					finally
					{
						((IDisposable)val)?.Dispose();
					}
				}
			}
		}
		DrawCommands();
	}

	public virtual void OnConfigChange(string fieldName)
	{
	}

	internal object? GetConfigObjectInternal()
	{
		return GetConfigObject();
	}

	protected void CallHooks(string methodName)
	{
		foreach (PropertyInfo hook in Hooks)
		{
			object value = hook.GetValue(this);
			if (value != null)
			{
				Debug("Calling " + methodName + " on " + hook.Name);
				typeof(Hook<>).MakeGenericType(hook.PropertyType.GetGenericArguments().First()).GetMethod(methodName)?.Invoke(value, null);
			}
		}
		if ((!(methodName == "Enable") && !(methodName == "Disable")) || 1 == 0)
		{
			return;
		}
		foreach (FieldInfo ezHook in EzHooks)
		{
			object value2 = ezHook.GetValue(this);
			if (value2 != null)
			{
				value2?.GetType()?.GetMethod(methodName)?.Invoke(value2, null);
			}
		}
	}

	internal virtual void EnableInternal()
	{
		//IL_014b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0155: Expected Obj, but got Unknown
		//IL_01de: Unknown result type (might be due to invalid IL or missing references)
		//IL_01e8: Expected Obj, but got Unknown
		if (!Ready || Outdated || Disabled || Enabled)
		{
			return;
		}
		if (Requirements.Any((BaseIPC r) => !r.IsLoaded))
		{
			ModuleMessage("Feature not enabled due to missing dependencies. Please install them then re-enable this feature.");
			return;
		}
		if (!MeetsClientStructsRequirements())
		{
			ModuleMessage($"Feature not enabled due to invalid ClientStructs version [{IDalamudPluginInterfaceExtensions.get_ClientStructsVersion(Svc.Interface)}].");
			return;
		}
		if (CachedWindowType != null && _window == null)
		{
			try
			{
				object? obj = (typeof(EzConfigGui).GetMethod("GetWindow", Array.Empty<Type>())?.MakeGenericMethod(CachedWindowType))?.Invoke(null, null);
				Window val = (Window)((obj is Window) ? obj : null);
				if (val != null)
				{
					_window = val;
				}
				else
				{
					ConstructorInfo constructor = CachedWindowType.GetConstructor(new Type[1] { CachedType });
					if (constructor != null)
					{
						_window = (Window)constructor.Invoke(new object[1] { this });
					}
					else
					{
						constructor = CachedWindowType.GetConstructor(Array.Empty<Type>());
						if (!(constructor != null))
						{
							throw new InvalidOperationException($"Window type {CachedWindowType.Name} must have either a parameterless constructor or a constructor that takes {CachedType.Name}.");
						}
						_window = (Window)constructor.Invoke(Array.Empty<object>());
					}
					if (_window != null)
					{
						EzConfigGui.WindowSystem.AddWindow((IWindow)(object)_window);
					}
				}
			}
			catch (Exception ex)
			{
				Error(ex, "Failed to create window " + CachedWindowType.Name);
				LastInternalException = ex;
				return;
			}
		}
		try
		{
			EnableCommands();
		}
		catch (Exception ex2)
		{
			Error(ex2, "Unexpected error during Enable (Commands)");
			LastInternalException = ex2;
		}
		try
		{
			CallHooks("Enable");
		}
		catch (Exception ex3)
		{
			Error(ex3, "Unexpected error during Enable (Hooks)");
			LastInternalException = ex3;
			return;
		}
		try
		{
			Enable();
		}
		catch (Exception ex4)
		{
			Error(ex4, "Unexpected error during Enable");
			LastInternalException = ex4;
			return;
		}
		LastInternalException = null;
		Enabled = true;
	}

	public bool CanBeEnabled()
	{
		if (Ready && !Outdated && !Disabled && Requirements.All((BaseIPC r) => r.IsLoaded))
		{
			return MeetsClientStructsRequirements();
		}
		return false;
	}

	public bool MeetsClientStructsRequirements()
	{
		if (!Plugin.P.IsLocalCs)
		{
			if (IDalamudPluginInterfaceExtensions.get_ClientStructsVersion(Svc.Interface) <= RequiredClientStructsVersion.Max)
			{
				return IDalamudPluginInterfaceExtensions.get_ClientStructsVersion(Svc.Interface) >= RequiredClientStructsVersion.Min;
			}
			return false;
		}
		return true;
	}

	internal virtual void DisableInternal(bool isDisposing = false)
	{
		if (!Enabled)
		{
			return;
		}
		try
		{
			DisableCommands();
		}
		catch (Exception ex)
		{
			Error(ex, "Unexpected error during Disable (Commands)");
			LastInternalException = ex;
		}
		if (!isDisposing)
		{
			try
			{
				CallHooks("Disable");
			}
			catch (Exception ex2)
			{
				Error(ex2, "Unexpected error during Disable (Hooks)");
				LastInternalException = ex2;
			}
		}
		try
		{
			Disable();
		}
		catch (Exception ex3)
		{
			Error(ex3, "Unexpected error during Disable");
			LastInternalException = ex3;
		}
		if (_window != null && CachedWindowType != null)
		{
			try
			{
				EzConfigGui.WindowSystem.RemoveWindow((IWindow)(object)_window);
				_window = null;
			}
			catch (Exception exception)
			{
				Error(exception, "Failed to remove window " + CachedWindowType.Name);
			}
		}
		Enabled = false;
	}

	internal virtual void DisposeInternal()
	{
		if (!Disposed)
		{
			DisableInternal(isDisposing: true);
			try
			{
				CallHooks("Dispose");
			}
			catch (Exception ex)
			{
				Error(ex, "Unexpected error during Dispose (Hooks)");
				LastInternalException = ex;
			}
			try
			{
				Dispose();
			}
			catch (Exception ex2)
			{
				Error(ex2, "Unexpected error during Dispose");
				LastInternalException = ex2;
			}
			Ready = false;
			Disposed = true;
		}
	}

	internal virtual void OnConfigChangeInternal(string fieldName)
	{
		foreach (MethodInfo commandHandler in CommandHandlers)
		{
			CommandHandlerAttribute customAttribute = commandHandler.GetCustomAttribute<CommandHandlerAttribute>();
			if (customAttribute.ConfigFieldName != fieldName)
			{
				continue;
			}
			bool flag = string.IsNullOrEmpty(customAttribute.ConfigFieldName);
			if (!string.IsNullOrEmpty(customAttribute.ConfigFieldName) && CachedConfigType != null)
			{
				object configObject = GetConfigObject();
				if (configObject != null)
				{
					flag |= (CachedConfigType.GetField(customAttribute.ConfigFieldName)?.GetValue(configObject) as bool?) ?? throw new InvalidOperationException($"Configuration field {customAttribute.ConfigFieldName} in {CachedConfigType.Name} not found.");
				}
			}
			if (flag)
			{
				Ipc[] array = (from id in commandHandler.GetCustomAttributes<RequiresAttribute>().SelectMany((RequiresAttribute r) => EnumExtensions.get_Flags(r.Id))
					where id != Ipc.None
					select id).Distinct().ToArray();
				if (array != null && array.Length > 0 && !Service.IPC.AreAllLoaded(array))
				{
					BaseIPC[] missing = Service.IPC.GetMissing(array);
					Warning("Cannot enable command(s) [" + string.Join(", ", customAttribute.Commands) + "]: missing dependencies: " + string.Join(", ", missing.Select((BaseIPC ipc) => ipc.Name)));
					flag = false;
				}
			}
			if (flag)
			{
				string[] commands = customAttribute.Commands;
				foreach (string command in commands)
				{
					EnableCommand(command, customAttribute.HelpMessage, commandHandler, customAttribute);
				}
			}
			else
			{
				string[] commands = customAttribute.Commands;
				foreach (string command2 in commands)
				{
					DisableCommand(command2);
				}
			}
		}
		try
		{
			OnConfigChange(fieldName);
		}
		catch (Exception ex)
		{
			Error(ex, "Unexpected error during OnConfigChange");
			LastInternalException = ex;
		}
	}

	protected virtual void EnableCommands(bool onlyAbsent = false)
	{
		foreach (MethodInfo commandHandler in CommandHandlers)
		{
			CommandHandlerAttribute customAttribute = commandHandler.GetCustomAttribute<CommandHandlerAttribute>();
			bool flag = string.IsNullOrEmpty(customAttribute.ConfigFieldName);
			if (!string.IsNullOrEmpty(customAttribute.ConfigFieldName) && CachedConfigType != null)
			{
				object configObject = GetConfigObject();
				if (configObject != null)
				{
					flag |= (CachedConfigType.GetField(customAttribute.ConfigFieldName)?.GetValue(configObject) as bool?) ?? throw new InvalidOperationException($"Configuration field {customAttribute.ConfigFieldName} in {CachedConfigType.Name} not found.");
				}
			}
			if (flag)
			{
				Ipc[] array = (from id in commandHandler.GetCustomAttributes<RequiresAttribute>().SelectMany((RequiresAttribute r) => EnumExtensions.get_Flags(r.Id))
					where id != Ipc.None
					select id).Distinct().ToArray();
				if (array != null && array.Length > 0 && !Service.IPC.AreAllLoaded(array))
				{
					if (!onlyAbsent)
					{
						BaseIPC[] missing = Service.IPC.GetMissing(array);
						string text = ((missing.Length != 0) ? string.Join(", ", missing.Select((BaseIPC ipc) => ipc.Name)) : "one or more required IPCs are not registered");
						Warning("Cannot enable command(s) [" + string.Join(", ", customAttribute.Commands) + "]: missing dependencies: " + text);
					}
					continue;
				}
			}
			if (!flag)
			{
				continue;
			}
			string[] commands = customAttribute.Commands;
			foreach (string text2 in commands)
			{
				if (!onlyAbsent || !Svc.Commands.Commands.ContainsKey(text2))
				{
					EnableCommand(text2, customAttribute.HelpMessage, commandHandler, customAttribute);
				}
			}
		}
	}

	internal void RefreshCommands()
	{
		if (!Enabled || !CanBeEnabled())
		{
			return;
		}
		try
		{
			EnableCommands(onlyAbsent: true);
		}
		catch (Exception ex)
		{
			Error(ex, "Unexpected error during RefreshCommands");
			LastInternalException = ex;
		}
	}

	protected virtual void DisableCommands()
	{
		foreach (MethodInfo commandHandler in CommandHandlers)
		{
			CommandHandlerAttribute customAttribute = commandHandler.GetCustomAttribute<CommandHandlerAttribute>();
			bool flag = string.IsNullOrEmpty(customAttribute.ConfigFieldName);
			if (!string.IsNullOrEmpty(customAttribute.ConfigFieldName) && CachedConfigType != null)
			{
				object configObject = GetConfigObject();
				if (configObject != null)
				{
					flag |= (CachedConfigType.GetField(customAttribute.ConfigFieldName)?.GetValue(configObject) as bool?) ?? throw new InvalidOperationException($"Configuration field {customAttribute.ConfigFieldName} in {CachedConfigType.Name} not found.");
				}
			}
			if (flag)
			{
				string[] commands = customAttribute.Commands;
				foreach (string command in commands)
				{
					DisableCommand(command);
				}
			}
		}
	}

	protected void DrawCommands()
	{
		//IL_00d5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00da: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0110: Unknown result type (might be due to invalid IL or missing references)
		//IL_014c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0151: Unknown result type (might be due to invalid IL or missing references)
		//IL_0176: Unknown result type (might be due to invalid IL or missing references)
		//IL_0193: Unknown result type (might be due to invalid IL or missing references)
		IEnumerable<CommandHandlerAttribute> enumerable = from m in CommandHandlers
			select m.GetCustomAttribute<CommandHandlerAttribute>() into attr
			where string.IsNullOrEmpty(attr.ConfigFieldName) || (CachedConfigType != null && GetConfigObject() != null && (bool?)CachedConfigType.GetField(attr.ConfigFieldName)?.GetValue(GetConfigObject()) == true)
			where attr.Commands.Any((string cmd) => Svc.Commands.Commands.ContainsKey(cmd))
			select attr;
		if (!enumerable.Any())
		{
			return;
		}
		ComplexTweaks.Utilities.Extensions.ImGuiExtensions.DrawSection("Available Commands");
		foreach (CommandHandlerAttribute item in enumerable)
		{
			foreach (string item2 in item.Commands.Where(Svc.Commands.Commands.ContainsKey))
			{
				IReadOnlyCommandInfo val = Svc.Commands.Commands[item2];
				ImU8String val2 = new ImU8String(0, 1);
				val2.AppendFormatted<string>(item2);
				ImGui.Text(val2);
				if (!string.IsNullOrEmpty(val.HelpMessage))
				{
					ImGui.SameLine();
					ImGui.TextColoredWrapped((uint)Colors.Grey, ImU8String.op_Implicit(val.HelpMessage));
				}
				if (item.SubCommands.Count == 0)
				{
					continue;
				}
				foreach (SubCommand subCommand in item.SubCommands)
				{
					IndentDisposable val3 = ComplexTweaks.Utilities.Extensions.ImGuiExtensions.ConfigIndent();
					try
					{
						ImU8String val4 = new ImU8String(1, 2);
						val4.AppendFormatted<string>(item2);
						val4.AppendLiteral(" ");
						val4.AppendFormatted<string>(subCommand.Subcommand);
						ImGui.Text(val4);
						ImGui.SameLine();
						ImGui.TextColoredWrapped((uint)Colors.Grey, ImU8String.op_Implicit(subCommand.HelpMessage));
					}
					finally
					{
						((IDisposable)val3)?.Dispose();
					}
				}
			}
		}
	}

	private void EnableCommand(string command, string helpMessage, MethodInfo methodInfo, CommandHandlerAttribute attr)
	{
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Expected Obj, but got Unknown
		//IL_0056: Unknown result type (might be due to invalid IL or missing references)
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Expected Obj, but got Unknown
		HandlerDelegate originalHandler = methodInfo.CreateDelegate<HandlerDelegate>((object?)this);
		if (Svc.Commands.Commands.ContainsKey(command))
		{
			Svc.Commands.RemoveHandler(command);
		}
		if (Svc.Commands.AddHandler(command, new CommandInfo((HandlerDelegate)handler)
		{
			HelpMessage = helpMessage,
			DisplayOrder = 1
		}))
		{
			Log("Added CommandHandler for " + command);
		}
		else
		{
			Warning("Could not add CommandHandler for " + command);
		}
		void handler(string cmd, string args)
		{
			Ipc[] array = (from id in methodInfo.GetCustomAttributes<RequiresAttribute>().SelectMany((RequiresAttribute r) => EnumExtensions.get_Flags(r.Id))
				where id != Ipc.None
				select id).Distinct().ToArray();
			if (array != null && array.Length > 0 && !Service.IPC.AreAllLoaded(array))
			{
				BaseIPC[] missing = Service.IPC.GetMissing(array);
				ModuleMessage("Command " + cmd + " requires: " + string.Join(", ", missing.Select((BaseIPC ipc) => ipc.Name)));
			}
			else
			{
				originalHandler.Invoke(cmd, args);
			}
		}
	}

	private void DisableCommand(string command)
	{
		if (Svc.Commands.RemoveHandler(command))
		{
			Log("Removed CommandHandler for " + command);
		}
		else
		{
			Warning("Could not remove CommandHandler for " + command);
		}
	}

	public void Log(string messageTemplate)
	{
		Information(messageTemplate);
	}

	public void Log(Exception exception, string messageTemplate)
	{
		Information(exception, messageTemplate);
	}

	public void Verbose(string messageTemplate)
	{
		PluginLog.Verbose("[" + InternalName + "] " + messageTemplate);
	}

	public void Verbose(Exception exception, string messageTemplate)
	{
		exception.LogVerbose("[" + InternalName + "] " + messageTemplate);
	}

	public void Debug(string messageTemplate)
	{
		PluginLog.Debug("[" + InternalName + "] " + messageTemplate);
	}

	public void Debug(Exception exception, string messageTemplate)
	{
		exception.LogDebug("[" + InternalName + "] " + messageTemplate);
	}

	public void Information(string messageTemplate)
	{
		PluginLog.Information("[" + InternalName + "] " + messageTemplate);
	}

	public void Information(Exception exception, string messageTemplate)
	{
		exception.LogInfo("[" + InternalName + "] " + messageTemplate);
	}

	public void Warning(string messageTemplate)
	{
		PluginLog.Warning("[" + InternalName + "] " + messageTemplate);
	}

	public void Warning(Exception exception, string messageTemplate)
	{
		exception.LogWarning("[" + InternalName + "] " + messageTemplate);
	}

	public void Error(string messageTemplate)
	{
		PluginLog.Error("[" + InternalName + "] " + messageTemplate);
	}

	public void Error(Exception exception, string messageTemplate)
	{
		exception.Log("[" + InternalName + "] " + messageTemplate);
	}

	public void Fatal(string messageTemplate)
	{
		PluginLog.Fatal("[" + InternalName + "] " + messageTemplate);
	}

	public void Fatal(Exception exception, string messageTemplate)
	{
		exception.LogFatal("[" + InternalName + "] " + messageTemplate);
	}

	public void ModuleMessage(SeString messageTemplate)
	{
		ModuleMessage(messageTemplate.TextValue);
	}

	public void ModuleMessage(string messageTemplate)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Expected Obj, but got Unknown
		XivChatEntry val = new XivChatEntry
		{
			Message = new SeStringBuilder().AddUiForeground("[" + Name + "] ", (ushort)62).Append(messageTemplate).Build()
		};
		Svc.Chat.Print(val);
	}
}
