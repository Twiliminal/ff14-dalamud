using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Lumina.Extensions;

namespace BossMod;

public sealed class ConfigRoot : IDisposable
{
	private record LazyNode(ConfigNode Node, EventSubscription OnModified);

	public Event Modified = new Event();

	public Version AssemblyVersion = new Version();

	public Version PreviousAssemblyVersion = new Version();

	private readonly Dictionary<Type, LazyNode?> _nodes = new Dictionary<Type, LazyNode>();

	private readonly JsonDocument _document;

	private readonly JsonElement _payload;

	private readonly JsonSerializerOptions _opts;

	public IEnumerable<Type> Nodes => _nodes.Keys;

	private void ScanAssembly(Assembly assembly)
	{
		foreach (Type item in from t in Utils.GetDerivedTypes<ConfigNode>(assembly)
			where !t.IsAbstract
			select t)
		{
			_nodes.Add(item, null);
		}
	}

	private void UnloadFrom(Assembly assembly)
	{
		foreach (Type item in _nodes.Keys.Where((Type k) => k.Assembly == assembly))
		{
			if (_nodes.Remove(item, out LazyNode value))
			{
				value?.OnModified.Dispose();
			}
		}
	}

	public void Reload(IEnumerable<Assembly> old, IEnumerable<Assembly> @new)
	{
		foreach (Assembly item in old)
		{
			UnloadFrom(item);
		}
		foreach (Assembly item2 in @new)
		{
			ScanAssembly(item2);
		}
	}

	public T Get<T>() where T : ConfigNode
	{
		return Get<T>(typeof(T));
	}

	public T Get<T>(Type derived) where T : ConfigNode
	{
		if (!_nodes.TryGetValue(derived, out LazyNode value))
		{
			throw new InvalidOperationException($"{derived} is not a valid config type");
		}
		if (value != null)
		{
			return (T)value.Node;
		}
		T val = (T)Activator.CreateInstance(derived);
		JsonProperty? jsonProperty = LinqExtensions.FirstOrNull<JsonProperty>((IEnumerable<JsonProperty>)_payload.EnumerateObject(), (Predicate<JsonProperty>)((JsonProperty o) => o.Name == derived.FullName));
		if (jsonProperty.HasValue)
		{
			JsonProperty valueOrDefault = jsonProperty.GetValueOrDefault();
			try
			{
				val.Deserialize(valueOrDefault.Value, _opts);
			}
			catch (AggregateException ex)
			{
				Service.PluginLog.Warning((Exception)ex, "An error occurred while deserializing config option '" + derived.FullName + "'. It will have its default value.", Array.Empty<object>());
			}
		}
		_nodes[derived] = new LazyNode(val, val.Modified.Subscribe(Modified.Fire));
		return val;
	}

	public ConfigListener<T> GetAndSubscribe<T>(Action<T> modified) where T : ConfigNode
	{
		return new ConfigListener<T>(Get<T>(), modified);
	}

	public ConfigRoot(FileInfo file)
	{
		_opts = Serialization.BuildSerializationOptions();
		if (file.Exists)
		{
			try
			{
				(JsonDocument, JsonElement) tuple = ConfigConverter.Schema.Load(file);
				_document = tuple.Item1;
				_payload = tuple.Item2;
				AssemblyVersion = (_document.RootElement.TryGetProperty("AssemblyVersion", out var value) ? new Version(value.GetString() ?? "") : new Version());
				return;
			}
			catch (Exception ex)
			{
				Service.PluginLog.Warning(ex, "Unable to load plugin configuration; a blank configuration will be loaded instead", Array.Empty<object>());
			}
		}
		_document = JsonDocument.Parse("{\"payload\":{}}");
		_payload = _document.RootElement.GetProperty("payload");
	}

	public void SaveToFile(FileInfo file)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(Path.GetTempFileName());
			Dictionary<string, JsonElement> extraProperties = _payload.EnumerateObject().ToDictionary((JsonProperty t) => t.Name, (JsonProperty t) => t.Value);
			ConfigConverter.Schema.Save(fileInfo, (Utf8JsonWriter jwriter) =>
			{
				jwriter.WriteStartObject();
				JsonSerializerOptions ser = Serialization.BuildSerializationOptions();
				foreach (Type key in _nodes.Keys)
				{
					extraProperties.Remove(key.FullName);
					jwriter.WritePropertyName(key.FullName);
					Get<ConfigNode>(key).Serialize(jwriter, ser);
				}
				foreach (var (text4, jsonElement2) in extraProperties)
				{
					Service.PluginLog.Verbose("serializing dangling config property " + text4, Array.Empty<object>());
					jwriter.WritePropertyName(text4);
					jsonElement2.WriteTo(jwriter);
				}
				jwriter.WriteEndObject();
				jwriter.WriteString("AssemblyVersion", AssemblyVersion.ToString());
			});
			string fullName = file.FullName;
			string text = Path.ChangeExtension(file.FullName, "json.bak");
			string text2 = fullName;
			File.Delete(text);
			if (File.Exists(text2))
			{
				File.Move(text2, text);
			}
			fileInfo.MoveTo(text2);
		}
		catch (Exception value)
		{
			Service.Log($"Failed to save config to {file.FullName}: {value}");
		}
	}

	public List<string> ConsoleCommand(ReadOnlySpan<char> cmd)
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
			foreach (Type key2 in _nodes.Keys)
			{
				if (key2.Name.Contains(value, StringComparison.CurrentCultureIgnoreCase))
				{
					if (key2.Name.Length == value.Length)
					{
						list2.Clear();
						list2.Add(Get<ConfigNode>(key2));
						break;
					}
					list2.Add(Get<ConfigNode>(key2));
				}
			}
			if (list2.Count == 0)
			{
				list.Add("未找到配置类型。有效类型：");
				foreach (Type key3 in _nodes.Keys)
				{
					list.Add("- " + key3.Name);
				}
			}
			else if (list2.Count > 1)
			{
				list.Add("配置类型不明确，请输入更长的匹配文本。匹配项：");
				foreach (ConfigNode item in list2)
				{
					list.Add("- " + item.GetType().Name);
				}
			}
			else if (num == 1)
			{
				list.Add("用法：/vbm cfg <配置类型> <字段> <值>");
				list.Add(list2[0].GetType().Name + " 的有效字段：");
				foreach (FieldInfo item2 in from f in list2[0].GetType().GetFields()
					where f.GetCustomAttribute<PropertyDisplayAttribute>() != null
					select f)
				{
					list.Add("- " + item2.Name);
				}
			}
			else
			{
				range = destination[1];
				ReadOnlySpan<char> value2 = cmd[range.Start..range.End];
				List<FieldInfo> list3 = new List<FieldInfo>();
				foreach (FieldInfo item3 in from f in list2[0].GetType().GetFields()
					where f.GetCustomAttribute<PropertyDisplayAttribute>() != null
					select f)
				{
					if (item3.Name.Contains(value2, StringComparison.CurrentCultureIgnoreCase))
					{
						if (item3.Name.Length == value2.Length)
						{
							list3.Clear();
							list3.Add(item3);
							break;
						}
						list3.Add(item3);
					}
				}
				if (list3.Count == 0)
				{
					list.Add($"未找到字段 {value2}，有效字段：");
					foreach (FieldInfo item4 in from f in list2[0].GetType().GetFields()
						where f.GetCustomAttribute<PropertyDisplayAttribute>() != null
						select f)
					{
						list.Add("- " + item4.Name);
					}
				}
				else if (list3.Count > 1)
				{
					list.Add("字段名不明确，请输入更长的匹配文本。匹配项：");
					foreach (FieldInfo item5 in list3)
					{
						list.Add("- " + item5.Name);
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
							list2[0].Modified.Fire();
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

	public void Dispose()
	{
		foreach (KeyValuePair<Type, LazyNode> node in _nodes)
		{
			node.Deconstruct(out var _, out var value);
			value?.OnModified.Dispose();
		}
		_nodes.Clear();
		_document.Dispose();
	}
}
