using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace BossMod;

public class ConfigRoot
{
	public Event Modified = new Event();

	public Version AssemblyVersion = new Version();

	private readonly Dictionary<Type, ConfigNode> _nodes = new Dictionary<Type, ConfigNode>();

	public IEnumerable<ConfigNode> Nodes => _nodes.Values;

	public void Initialize()
	{
		foreach (Type item in from t in Utils.GetDerivedTypes<ConfigNode>(Assembly.GetExecutingAssembly())
			where !t.IsAbstract
			select t)
		{
			if (!(Activator.CreateInstance(item) is ConfigNode configNode))
			{
				Service.Log($"[Config] Failed to create an instance of {item}");
			}
			else
			{
				configNode.Modified.Subscribe(Modified.Fire);
				_nodes[item] = configNode;
			}
		}
	}

	public T Get<T>() where T : ConfigNode
	{
		return (T)_nodes[typeof(T)];
	}

	public T Get<T>(Type derived) where T : ConfigNode
	{
		return (T)_nodes[derived];
	}

	public ConfigListener<T> GetAndSubscribe<T>(Action<T> modified) where T : ConfigNode
	{
		return new ConfigListener<T>(Get<T>(), modified);
	}

	public void LoadFromFile(FileInfo file)
	{
		try
		{
			(JsonDocument, JsonElement) tuple = ConfigConverter.Schema.Load(file);
			using JsonDocument jsonDocument = tuple.Item1;
			JsonSerializerOptions ser = Serialization.BuildSerializationOptions();
			foreach (JsonProperty item in tuple.Item2.EnumerateObject())
			{
				Type type = Type.GetType(item.Name);
				ConfigNode configNode = ((type != null) ? _nodes.GetValueOrDefault(type) : null);
				try
				{
					configNode?.Deserialize(item.Value, ser);
				}
				catch (AggregateException ex)
				{
					Service.Logger.Warning((Exception)ex, "An error occurred while deserializing the plugin config. As a result, some settings may have unexpected values.", Array.Empty<object>());
				}
			}
			AssemblyVersion = (jsonDocument.RootElement.TryGetProperty("AssemblyVersion", out var value) ? new Version(value.GetString() ?? "") : new Version());
		}
		catch (Exception value2)
		{
			Service.Log($"Failed to load config from {file.FullName}: {value2}");
		}
	}

	public void SaveToFile(FileInfo file)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(Path.GetTempFileName());
			ConfigConverter.Schema.Save(fileInfo, (Utf8JsonWriter jwriter) =>
			{
				jwriter.WriteStartObject();
				JsonSerializerOptions ser = Serialization.BuildSerializationOptions();
				foreach (var (type2, configNode2) in _nodes)
				{
					jwriter.WritePropertyName(type2.FullName);
					configNode2.Serialize(jwriter, ser);
				}
				jwriter.WriteEndObject();
				jwriter.WriteString("AssemblyVersion", AssemblyVersion.ToString());
			});
			if (file.Exists)
			{
				fileInfo.Replace(file.FullName, Path.ChangeExtension(file.FullName, "json.bak"));
			}
			else
			{
				fileInfo.MoveTo(file.FullName);
			}
		}
		catch (Exception value)
		{
			Service.Log($"Failed to save config to {file.FullName}: {value}");
		}
	}

	public List<string> ConsoleCommand(ReadOnlySpan<char> cmd, bool save = true)
	{
		Span<Range> destination = stackalloc Range[3];
		int num = cmd.Split(destination, ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		List<string> list = new List<string>();
		if (num == 0)
		{
			list.Add("用法：/vbm cfg <配置类型> <字段> <值>");
			list.Add("配置类型和字段都可以缩写。有效的配置类型：");
			foreach (Type key in _nodes.Keys)
			{
				list.Add("- " + key.Name);
			}
		}
		else
		{
			Range range = destination[0];
			ReadOnlySpan<char> value = cmd[range.Start..range.End];
			List<ConfigNode> list2 = new List<ConfigNode>();
			foreach (var (type2, item) in _nodes)
			{
				if (type2.Name.Contains(value, StringComparison.CurrentCultureIgnoreCase))
				{
					if (type2.Name.Length == value.Length)
					{
						list2.Clear();
						list2.Add(item);
						break;
					}
					list2.Add(item);
				}
			}
			if (list2.Count == 0)
			{
				list.Add("未找到配置类型。有效类型：");
				foreach (Type key2 in _nodes.Keys)
				{
					list.Add("- " + key2.Name);
				}
			}
			else if (list2.Count > 1)
			{
				list.Add("配置类型不明确，请输入更长的匹配文本。匹配项：");
				foreach (ConfigNode item2 in list2)
				{
					list.Add("- " + item2.GetType().Name);
				}
			}
			else if (num == 1)
			{
				list.Add("用法：/vbm cfg <配置类型> <字段> <值>");
				list.Add(list2[0].GetType().Name + " 的有效字段：");
				foreach (FieldInfo item3 in from f in list2[0].GetType().GetFields()
					where f.GetCustomAttribute<PropertyDisplayAttribute>() != null
					select f)
				{
					list.Add("- " + item3.Name);
				}
			}
			else
			{
				range = destination[1];
				ReadOnlySpan<char> value2 = cmd[range.Start..range.End];
				List<FieldInfo> list3 = new List<FieldInfo>();
				foreach (FieldInfo item4 in from f in list2[0].GetType().GetFields()
					where f.GetCustomAttribute<PropertyDisplayAttribute>() != null
					select f)
				{
					if (item4.Name.Contains(value2, StringComparison.CurrentCultureIgnoreCase))
					{
						if (item4.Name.Length == value2.Length)
						{
							list3.Clear();
							list3.Add(item4);
							break;
						}
						list3.Add(item4);
					}
				}
				if (list3.Count == 0)
				{
					list.Add($"未找到字段 {value2}，有效字段：");
					foreach (FieldInfo item5 in from f in list2[0].GetType().GetFields()
						where f.GetCustomAttribute<PropertyDisplayAttribute>() != null
						select f)
					{
						list.Add("- " + item5.Name);
					}
				}
				else if (list3.Count > 1)
				{
					list.Add("字段名不明确，请输入更长的匹配文本。匹配项：");
					foreach (FieldInfo item6 in list3)
					{
						list.Add("- " + item6.Name);
					}
				}
				else if (num == 2)
				{
					try
					{
						list.Add(list3[0].GetValue(list2[0])?.ToString() ?? $"无法获取 {list2[0].GetType().Name}.{list3[0].Name} 的值");
					}
					catch (Exception value3)
					{
						list.Add($"无法获取 {list2[0].GetType().Name}.{list3[0].Name} 的值：{value3}");
					}
				}
				else
				{
					range = destination[2];
					ReadOnlySpan<char> readOnlySpan = cmd[range.Start..range.End];
					try
					{
						object obj = FromConsoleString(readOnlySpan, list3[0].FieldType);
						if (obj == null)
						{
							list.Add($"无法将 '{readOnlySpan}' 转换为 {list3[0].FieldType}");
						}
						else
						{
							list3[0].SetValue(list2[0], obj);
							if (save)
							{
								list2[0].Modified.Fire();
							}
						}
					}
					catch (Exception value4)
					{
						list.Add($"无法将 {list2[0].GetType().Name}.{list3[0].Name} 设置为 {readOnlySpan}：{value4}");
					}
				}
			}
		}
		return list;
	}

	private object? FromConsoleString(ReadOnlySpan<char> str, Type t)
	{
		if (!(t == typeof(bool)))
		{
			if (!(t == typeof(float)))
			{
				if (!(t == typeof(int)))
				{
					if (!t.IsAssignableTo(typeof(Enum)))
					{
						return null;
					}
					return Enum.Parse(t, str);
				}
				return int.Parse(str);
			}
			return float.Parse(str);
		}
		return bool.Parse(str);
	}
}
