using System;
using System.IO;
using System.Threading.Tasks;
using ECommons.DalamudServices;
using ECommons.Logging;

namespace ECommons.Configuration;

/// <summary>
/// A class that aims to significantly simplify working with Dalamud configuration.
/// 1. Does not includes type definitions, which allows changing underlying type if it can be deserialized from existing data (list into array...)
/// 2. Provides anti-corruption mechanism, reducing chance of data loss if game crashes or power goes off during configuration writing
/// 3. Allows to very easily load default configuration as well as additional configuration, taking path to config folder into account.
/// 4. Allows you to redefine serializer with your own implementation upon serializing or in general for the whole EzConfig module.
/// 5. Solves the issues with default Dalamud serialization settings where default values of collection will stay in addition to ones that were deserialized.
/// </summary>
public static class EzConfig
{
	private static bool WasCalled;

	public static string? PluginConfigDirectoryOverride { get; set; }

	public static bool UseDefaultAsyncSave { get; set; }

	public static Action<string, string>? SaveFileActionOverride
	{
		get
		{
			return field;
		}
		set
		{
			if (field != null)
			{
				throw new InvalidOperationException("Can not change override once it has been set");
			}
		}
	}

	/// <summary>
	/// Full path to default configuration file.
	/// </summary>
	public static string DefaultConfigurationFileName => Path.Combine(GetPluginConfigDirectory(), DefaultSerializationFactory.DefaultConfigFileName);

	/// <summary>
	/// Default configuration reference
	/// </summary>
	public static object? Config { get; private set; }

	/// <summary>
	/// Default serialization factory. Create a class that extends SerializationFactory, implement your own serializer and deserializer and assign DefaultSerializationFactory to it before loading any configurations to change serializer to your own liking.
	/// </summary>
	public static ISerializationFactory DefaultSerializationFactory
	{
		get
		{
			return EzConfigValueStorage.DefaultSerializationFactory;
		}
		set
		{
			if (WasCalled)
			{
				throw new InvalidOperationException("Can not change DefaultSerializationFactory after any configurations has been loaded or saved");
			}
			EzConfigValueStorage.DefaultSerializationFactory = value;
		}
	}

	public static event Action? OnSave;

	public static string GetPluginConfigDirectory()
	{
		if (PluginConfigDirectoryOverride == null)
		{
			return Svc.PluginInterface.GetPluginConfigDirectory();
		}
		string text = Path.Combine(new DirectoryInfo(Svc.PluginInterface.GetPluginConfigDirectory()).Parent.FullName, PluginConfigDirectoryOverride);
		Directory.CreateDirectory(text);
		return text;
	}

	public static T Get<T>()
	{
		return (T)Config;
	}

	public static T Set<T>(T newReference)
	{
		Config = newReference;
		return (T)Config;
	}

	/// <summary>
	/// Loads and returns default configuration file
	/// </summary>
	/// <typeparam name="T"></typeparam>
	/// <returns></returns>
	public static T Init<T>() where T : new()
	{
		Config = LoadConfiguration<T>(DefaultSerializationFactory.DefaultConfigFileName);
		return (T)Config;
	}

	/// <summary>
	/// Migrates old default configuration to EzConfig, if applicable. Must be called before Init.
	/// </summary>
	/// <typeparam name="T"></typeparam>
	/// <exception cref="T:System.NullReferenceException"></exception>
	public static void Migrate<T>() where T : new()
	{
		if (Config != null)
		{
			throw new NullReferenceException("Migrate must be called before initialization");
		}
		WasCalled = true;
		string defaultConfigurationFileName = DefaultConfigurationFileName;
		FileInfo fileInfo = ((PluginConfigDirectoryOverride == null) ? Svc.PluginInterface.ConfigFile : new FileInfo(Path.Combine(new DirectoryInfo(Svc.PluginInterface.GetPluginConfigDirectory()).Parent.FullName, PluginConfigDirectoryOverride + ".json")));
		if (!DefaultSerializationFactory.FileExists(defaultConfigurationFileName) && fileInfo.Exists)
		{
			PluginLog.Warning($"Migrating {fileInfo} into EzConfig system");
			Config = LoadConfiguration<T>(fileInfo.FullName, appendConfigDirectory: false);
			Save();
			Config = null;
			File.Move(fileInfo.FullName, $"{fileInfo}.old");
		}
		else
		{
			PluginLog.Information("Migrating conditions are not met, skipping...");
		}
	}

	/// <summary>
	/// Saves default configuration file, if applicable. 
	/// </summary>
	public static void Save()
	{
		if (Config != null)
		{
			Config.SaveConfiguration(DefaultSerializationFactory.DefaultConfigFileName, prettyPrint: true);
			if (OnSave != null)
			{
				GenericHelpers.Safe(OnSave.Invoke);
			}
		}
	}

	/// <summary>
	/// Saves arbitrary configuration file.
	/// </summary>
	/// <param name="Configuration">Configuration instance</param>
	/// <param name="path">Path to save to</param>
	/// <param name="prettyPrint">Inform serializer that you want pretty-print your configuration</param>
	/// <param name="appendConfigDirectory">If true, plugin configuration directory will be added to path</param>
	/// <param name="serializationFactory">If null, then default factory will be used.</param>
	/// <param name="writeFileAsync">Whether to perform writing operation in a separate thread. Serialization is performed in current thread.</param>
	public static void SaveConfiguration(this object Configuration, string path, bool prettyPrint = false, bool appendConfigDirectory = true, ISerializationFactory? serializationFactory = null, bool? writeFileAsync = null, bool? useReliableFileStorage = null)
	{
		WasCalled = true;
		if (serializationFactory == null)
		{
			serializationFactory = DefaultSerializationFactory;
		}
		bool valueOrDefault = writeFileAsync == true;
		if (!writeFileAsync.HasValue)
		{
			valueOrDefault = UseDefaultAsyncSave;
			writeFileAsync = valueOrDefault;
		}
		string serializedString = null;
		byte[] serializedBinary = null;
		if (serializationFactory.IsBinary)
		{
			serializedBinary = serializationFactory.SerializeAsBin(Configuration) ?? throw new NullReferenceException();
		}
		else
		{
			serializedString = serializationFactory.Serialize(Configuration, prettyPrint) ?? throw new NullReferenceException();
		}
		if (appendConfigDirectory)
		{
			path = Path.Combine(GetPluginConfigDirectory(), path);
		}
		if (writeFileAsync.Value)
		{
			Task.Run((Action)Write);
		}
		else
		{
			Write();
		}
		void Write()
		{
			try
			{
				lock (Configuration)
				{
					if (serializationFactory.IsBinary)
					{
						serializationFactory.WriteFile(path, serializedBinary);
					}
					else
					{
						serializationFactory.WriteFile(path, serializedString);
					}
				}
			}
			catch (Exception e)
			{
				e.Log();
			}
		}
	}

	/// <summary>
	/// Loads arbitrary configuration file or creates an empty one.
	/// </summary>
	/// <typeparam name="T"></typeparam>
	/// <param name="path">Where to load it from.</param>
	/// <param name="appendConfigDirectory">If true, plugin configuration directory will be added to path</param>
	/// <param name="serializationFactory">If null, then default factory will be used.</param>
	/// <returns></returns>
	public static T LoadConfiguration<T>(string path, bool appendConfigDirectory = true, ISerializationFactory? serializationFactory = null) where T : new()
	{
		WasCalled = true;
		if (serializationFactory == null)
		{
			serializationFactory = DefaultSerializationFactory;
		}
		if (appendConfigDirectory)
		{
			path = Path.Combine(GetPluginConfigDirectory(), path);
		}
		if (!serializationFactory.FileExists(path))
		{
			return new T();
		}
		T val;
		if (serializationFactory.IsBinary)
		{
			val = serializationFactory.Deserialize<T>(serializationFactory.ReadFileAsBin(path));
			if (val == null)
			{
				return new T();
			}
			return val;
		}
		val = serializationFactory.Deserialize<T>(serializationFactory.ReadFileAsText(path));
		if (val == null)
		{
			return new T();
		}
		return val;
	}

	internal static void Dispose()
	{
		OnSave = null;
	}
}
