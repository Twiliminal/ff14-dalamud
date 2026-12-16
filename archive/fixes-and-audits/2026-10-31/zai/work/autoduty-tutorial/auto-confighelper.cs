using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using AutoDuty.Configurations;
using AutoDuty.Data;
using ECommons.DalamudServices;

namespace AutoDuty.Helpers;

internal static class ConfigHelper
{
	private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

	internal static string GetConfig(string configName)
	{
		(PropertyInfo, object)? tuple2;
		(PropertyInfo, object)? tuple = (tuple2 = FindConfig(configName));
		if (!tuple.HasValue || tuple2?.Item1 == null)
		{
			Svc.Log.Error("Unable to find config: " + configName + ", please type /autoduty cfg list to see all available configs", Array.Empty<object>());
			return string.Empty;
		}
		if (tuple2.Value.Item1.ToString().Contains("Dalamud.Plugin", StringComparison.InvariantCultureIgnoreCase))
		{
			return string.Empty;
		}
		return tuple2.Value.Item1.GetValue(tuple2.Value.Item2).ToString() ?? string.Empty;
	}

	internal static object? ConvertConfigValue(Type configType, string configValue, out string failReason)
	{
		failReason = "value must be of type: " + configType.ToString().Replace("System.", "");
		if (configType == typeof(string))
		{
			return configValue;
		}
		if (configType.IsEnum)
		{
			if (Enum.TryParse(configType, configValue, ignoreCase: true, out object result))
			{
				return result;
			}
		}
		else
		{
			if ((object)configType != null && configType.IsGenericType && !configType.IsGenericTypeDefinition && configType.GetGenericTypeDefinition() == typeof(Nullable<>))
			{
				return Activator.CreateInstance(configType, ConvertConfigValue(configType.GetGenericArguments()[0], configValue, out failReason));
			}
			if (configType.GetInterface("IConvertible") != null)
			{
				return Convert.ChangeType(configValue, configType, CultureInfo.InvariantCulture);
			}
		}
		return null;
	}

	private static object? ModifyConfig(Type configType, string configValue, out string failReason)
	{
		return ConvertConfigValue(configType, configValue, out failReason);
	}

	internal static bool ModifyConfig(string configName, params string[] configValues)
	{
		if (configName == "leveling")
		{
			if (configValues.Length < 1)
			{
				Svc.Log.Info("Leveling Mode not set, correct usage: /autoduty cfg leveling LevelingModeEnum", Array.Empty<object>());
				return false;
			}
			if (!Enum.TryParse<Enums.LevelingMode>(configValues[0], ignoreCase: true, out var result))
			{
				Svc.Log.Info("Argument must be a LevelingMode Type, you inputted " + configValues[0] + ". Valid values are " + string.Join("|", from lm in Enum.GetValues<Enums.LevelingMode>()
					select lm.ToString()), Array.Empty<object>());
				return false;
			}
			switch (result)
			{
			case Enums.LevelingMode.Support:
				AutoDuty.Configuration.Meta.DutyModeEnum = Enums.DutyMode.Support;
				break;
			case Enums.LevelingMode.Trust_Group:
			case Enums.LevelingMode.Trust_Solo:
				AutoDuty.Configuration.Meta.DutyModeEnum = Enums.DutyMode.Trust;
				break;
			}
			AutoDuty.Plugin.LevelingModeEnum = result;
			return true;
		}
		(PropertyInfo? property, object? instance)? config;
		(PropertyInfo, object)? tuple = (config = FindConfig(configName));
		if (!tuple.HasValue || config?.property == null)
		{
			Svc.Log.Error("Unable to find config: " + configName + ", please type /autoduty cfg list to see all available configs", Array.Empty<object>());
			return false;
		}
		if (config.Value.property.PropertyType.ToString().Contains("Dalamud.Plugin", StringComparison.InvariantCultureIgnoreCase))
		{
			return false;
		}
		Type propertyType = config.Value.property.PropertyType;
		IList list;
		Type configType;
		string failReason;
		if (propertyType.IsAssignableTo(typeof(IList)))
		{
			list = (IList)config.Value.property.GetValue(config.Value.instance);
			configType = propertyType.GetElementType() ?? propertyType.GenericTypeArguments.First();
			string text = configValues[0];
			if (text != null)
			{
				int length = text.Length;
				if (length <= 6)
				{
					if (length != 3)
					{
						if (length == 6)
						{
							char c = text[0];
							if (c != 'd')
							{
								if (c != 'i')
								{
									if (c == 'r' && text == "remove")
									{
										goto IL_0466;
									}
								}
								else if (text == "insert")
								{
									if (list.IsFixedSize)
									{
										PrintError("Can't use insert on fixed size configs");
									}
									if (int.TryParse(configValues[1], out var result2))
									{
										for (int num = 2; num < configValues.Length; num++)
										{
											object obj = ModifyConfig(configType, configValues[num], out failReason);
											if (obj != null)
											{
												list.Insert(result2++, obj);
											}
										}
									}
								}
							}
							else if (text == "delete")
							{
								goto IL_0466;
							}
						}
					}
					else
					{
						char c = text[0];
						if ((uint)c <= 100u)
						{
							if (c != 'a')
							{
								if (c == 'd' && text == "del")
								{
									goto IL_0466;
								}
							}
							else if (text == "add")
							{
								if (list.IsFixedSize)
								{
									PrintError("Can't use add on fixed size configs");
								}
								string[] subArray = configValues[1..];
								foreach (string configValue in subArray)
								{
									object obj2 = ModifyConfig(configType, configValue, out failReason);
									if (obj2 != null)
									{
										list.Add(obj2);
									}
								}
							}
						}
						else if (c != 'r')
						{
							if (c == 's' && text == "set")
							{
								if (!list.IsFixedSize)
								{
									list.Clear();
								}
								for (int num2 = 1; num2 < configValues.Length; num2++)
								{
									object obj3 = ModifyConfig(configType, configValues[num2], out failReason);
									if (obj3 != null)
									{
										if (!list.IsFixedSize)
										{
											list.Add(obj3);
										}
										else
										{
											list[num2 - 1] = obj3;
										}
									}
								}
							}
						}
						else if (text == "rem")
						{
							goto IL_0466;
						}
					}
				}
				else if (length != 8)
				{
					if (length == 11)
					{
						char c = text[0];
						if (c != 'd')
						{
							if (c == 'r' && text == "removeentry")
							{
								goto IL_04a8;
							}
						}
						else if (text == "deleteentry")
						{
							goto IL_04a8;
						}
					}
				}
				else
				{
					char c = text[0];
					if (c != 'd')
					{
						if (c == 'r' && text == "rementry")
						{
							goto IL_04a8;
						}
					}
					else if (text == "delentry")
					{
						goto IL_04a8;
					}
				}
			}
		}
		else
		{
			object obj4 = ModifyConfig(propertyType, configValues[0], out string failReason2);
			if (obj4 != null)
			{
				config.Value.property.SetValue(config.Value.instance, obj4);
			}
			else
			{
				PrintError(failReason2);
			}
		}
		goto IL_059d;
		IL_0466:
		if (list.IsFixedSize)
		{
			PrintError("Can't use delete on fixed size configs");
		}
		for (int num3 = 1; num3 < configValues.Length; num3++)
		{
			if (int.TryParse(configValues[num3], out var result3))
			{
				list.RemoveAt(result3);
			}
		}
		goto IL_059d;
		IL_04a8:
		if (list.IsFixedSize)
		{
			PrintError("Can't use delete on fixed size configs");
		}
		for (int num4 = 1; num4 < configValues.Length; num4++)
		{
			object obj5 = ModifyConfig(configType, configValues[num4], out failReason);
			if (obj5 != null)
			{
				int index = list.IndexOf(obj5);
				if (num4 >= 0)
				{
					list.RemoveAt(index);
				}
			}
		}
		goto IL_059d;
		IL_059d:
		ConfigurationProfileV2.Save();
		return false;
		void PrintError(string text2)
		{
			Svc.Log.Error("Unable to set config setting: " + config.Value.property.Name + ": " + text2, Array.Empty<object>());
		}
	}

	internal static void ListConfig(object? instance = null, string? prefix = null)
	{
		if (instance == null)
		{
			instance = ConfigurationMain.Instance.GetCurrentConfig;
		}
		PropertyInfo[] properties = instance.GetType().GetProperties(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		if (properties.Length == 0)
		{
			return;
		}
		PropertyInfo[] array = properties;
		foreach (PropertyInfo propertyInfo in array)
		{
			if (propertyInfo.SetMethod != null && propertyInfo.PropertyType.IsAssignableTo(typeof(string)))
			{
				Svc.Log.Info($"{prefix}{propertyInfo.Name} = {propertyInfo.GetValue(instance)} ({propertyInfo.PropertyType.Name}", Array.Empty<object>());
			}
			if (propertyInfo.PropertyType.IsAssignableTo(typeof(IList)) && !propertyInfo.PropertyType.IsAssignableTo(typeof(string)))
			{
				IList list = (IList)propertyInfo.GetValue(instance);
				Type type = propertyInfo.PropertyType.GetElementType() ?? propertyInfo.PropertyType.GenericTypeArguments.FirstOrDefault() ?? propertyInfo.PropertyType.BaseType?.GetElementType() ?? propertyInfo.PropertyType.BaseType?.GenericTypeArguments.FirstOrDefault();
				if (type != null)
				{
					if (type.IsGenericType && type.GetGenericTypeDefinition().IsAssignableTo(typeof(Nullable<>)))
					{
						type = type.GetGenericArguments().First();
					}
					if (type.IsAssignableTo(typeof(Enum)) || type.IsAssignableTo(typeof(string)) || (type.IsAssignableTo(typeof(uint)) && propertyInfo.SetMethod != null))
					{
						Svc.Log.Info($"{prefix}{propertyInfo.Name} = {propertyInfo.GetValue(instance)} ({propertyInfo.PropertyType.Name}{(type.IsEnum ? (" " + string.Join(", ", Enum.GetNames(type))) : "")})", Array.Empty<object>());
						break;
					}
				}
				for (int j = 0; j < list.Count; j++)
				{
					object obj = list[j];
					if (obj != null)
					{
						ListConfig(obj, $"{prefix}{propertyInfo.Name}.[{j}/{obj?.GetType().Name}].");
					}
				}
				continue;
			}
			string? fullName = propertyInfo.PropertyType.FullName;
			if (fullName == null || !fullName.Contains("ConfigurationProfileV2"))
			{
				string? fullName2 = propertyInfo.PropertyType.FullName;
				if (fullName2 == null || !fullName2.Contains("LoopActionConfig"))
				{
					if (propertyInfo.SetMethod != null)
					{
						Svc.Log.Info($"{prefix}{propertyInfo.Name} = {propertyInfo.GetValue(instance)} ({propertyInfo.PropertyType.Name}{(propertyInfo.PropertyType.IsEnum ? (" " + string.Join(", ", Enum.GetNames(propertyInfo.PropertyType))) : "")})", Array.Empty<object>());
					}
					continue;
				}
			}
			object value = propertyInfo.GetValue(instance);
			if (value != null)
			{
				ListConfig(value, prefix + propertyInfo.Name + ".");
			}
		}
	}

	internal static (PropertyInfo? property, object? instance)? FindConfig(string configName, Type? type = null, object? instance = null)
	{
		if (instance == null)
		{
			instance = ConfigurationMain.Instance.GetCurrentConfig;
		}
		if ((object)type == null)
		{
			type = instance.GetType() ?? typeof(ConfigurationProfileV2);
		}
		Svc.Log.Debug("Config find : " + configName + " in " + type.Name, Array.Empty<object>());
		int num = configName.IndexOf('.');
		PropertyInfo[] properties;
		if (num > 0)
		{
			string text = configName.Substring(0, num);
			Svc.Log.Debug("Subconfig found: " + text, Array.Empty<object>());
			if (text[0] == '[' && type.IsAssignableTo(typeof(IList)))
			{
				IList list = (IList)instance;
				string text2 = text;
				string text3 = text2.Substring(1, text2.Length - 1 - 1);
				if (int.TryParse(text3, out var result) && list.Count <= result)
				{
					object obj = list[result];
					if (obj != null)
					{
						return FindConfig(configName.Substring(num + 1), obj.GetType(), obj);
					}
				}
				foreach (object item in list)
				{
					if (item.GetType().Name.Equals(text3))
					{
						return FindConfig(configName.Substring(num + 1), item.GetType(), item);
					}
				}
			}
			properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
			foreach (PropertyInfo propertyInfo in properties)
			{
				if (propertyInfo.Name.Equals(text, StringComparison.InvariantCultureIgnoreCase))
				{
					return FindConfig(configName.Substring(num + 1), propertyInfo.PropertyType, propertyInfo.GetValue(instance));
				}
			}
		}
		properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		foreach (PropertyInfo propertyInfo2 in properties)
		{
			if (propertyInfo2.Name.Equals(configName, StringComparison.InvariantCultureIgnoreCase))
			{
				return (propertyInfo2, instance);
			}
		}
		return null;
	}
}
