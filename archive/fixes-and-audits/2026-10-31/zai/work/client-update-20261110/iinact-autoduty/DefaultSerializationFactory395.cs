using System;
using System.IO;
using System.Reflection;
using System.Text;
using ECommons.ImGuiMethods;
using ECommons.Logging;
using ECommons.Reflection;
using ECommons.Reflection.FieldPropertyUnion;
using Newtonsoft.Json;

namespace ECommons.Configuration;

/// <summary>
/// Extend this class and override existing methods to create your own serialization factory.
/// </summary>
public class DefaultSerializationFactory : ISerializationFactory
{
	public virtual string DefaultConfigFileName => "DefaultConfig.json";

	public virtual bool IsBinary => false;

	/// <summary>
	/// Deserialization method.
	/// </summary>
	/// <typeparam name="T"></typeparam>
	/// <param name="inputData"></param>
	/// <returns></returns>
	public virtual T? Deserialize<T>(string inputData)
	{
		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0045: Expected Obj, but got Unknown
		IFieldPropertyUnion fieldPropertyUnion = typeof(T).GetFieldPropertyUnion("JsonSerializerSettings", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		JsonSerializerSettings val2;
		if (fieldPropertyUnion != null)
		{
			object? value = fieldPropertyUnion.GetValue(null);
			JsonSerializerSettings val = (JsonSerializerSettings)((value is JsonSerializerSettings) ? value : null);
			if (val != null)
			{
				val2 = val;
				PluginLog.Verbose("Using JSON serializer settings from object to perform deserialization");
				goto IL_0045;
			}
		}
		val2 = new JsonSerializerSettings
		{
			ObjectCreationHandling = (ObjectCreationHandling)2
		};
		goto IL_0045;
		IL_0045:
		return JsonConvert.DeserializeObject<T>(inputData, val2);
	}

	public virtual T? Deserialize<T>(byte[] inputData)
	{
		return Deserialize<T>(Encoding.UTF8.GetString(inputData));
	}

	public virtual byte[] ReadFileAsBin(string fullPath)
	{
		return File.ReadAllBytes(fullPath);
	}

	public virtual string ReadFileAsText(string fullPath)
	{
		return File.ReadAllText(fullPath, Encoding.UTF8);
	}

	public virtual bool FileExists(string fullPath)
	{
		return File.Exists(fullPath);
	}

	/// <summary>
	/// Serialization method
	/// </summary>
	/// <param name="config"></param>
	/// <param name="prettyPrint">A parameter that informs serializar that pretty-print should be used, if possible.</param>
	/// <returns></returns>
	public virtual string Serialize(object config, bool prettyPrint)
	{
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Expected Obj, but got Unknown
		IFieldPropertyUnion fieldPropertyUnion = config.GetType().GetFieldPropertyUnion("JsonSerializerSettings", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
		JsonSerializerSettings val2;
		if (fieldPropertyUnion != null)
		{
			object? value = fieldPropertyUnion.GetValue(null);
			JsonSerializerSettings val = (JsonSerializerSettings)((value is JsonSerializerSettings) ? value : null);
			if (val != null)
			{
				val2 = val;
				PluginLog.Verbose("Using JSON serializer settings from object to perform serialization");
				goto IL_0069;
			}
		}
		val2 = new JsonSerializerSettings
		{
			Formatting = (Formatting)(prettyPrint ? 1 : 0),
			DefaultValueHandling = (DefaultValueHandling)(config.GetType().IsDefined(typeof(IgnoreDefaultValueAttribute), inherit: false) ? 1 : 0)
		};
		goto IL_0069;
		IL_0069:
		return JsonConvert.SerializeObject(config, val2);
	}

	public string Serialize(object config)
	{
		return Serialize(config, prettyPrint: false);
	}

	public virtual byte[] SerializeAsBin(object config)
	{
		return Encoding.UTF8.GetBytes(Serialize(config));
	}

	public virtual void WriteFile(string fullPath, string data)
	{
		string text = fullPath + ".new";
		if (File.Exists(text))
		{
			string text2 = $"{text}.{DateTimeOffset.Now.ToUnixTimeMilliseconds()}";
			PluginLog.Warning("Detected unsuccessfully saved file " + text + ": moving to " + text2);
			Notify.Warning("Detected unsuccessfully saved configuration file.");
			File.Move(text, text2);
			PluginLog.Warning("Success. Please manually check " + text2 + " file contents.");
		}
		File.WriteAllText(text, data, Encoding.UTF8);
		File.Move(text, fullPath, overwrite: true);
	}

	public virtual void WriteFile(string fullPath, byte[] data)
	{
		string text = fullPath + ".new";
		if (File.Exists(text))
		{
			string text2 = $"{text}.{DateTimeOffset.Now.ToUnixTimeMilliseconds()}";
			PluginLog.Warning("Detected unsuccessfully saved file " + text + ": moving to " + text2);
			Notify.Warning("Detected unsuccessfully saved configuration file.");
			File.Move(text, text2);
			PluginLog.Warning("Success. Please manually check " + text2 + " file contents.");
		}
		File.WriteAllBytes(text, data);
		File.Move(text, fullPath, overwrite: true);
	}
}
