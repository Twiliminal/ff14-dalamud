using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Dalamud.Plugin.Internal.Loader.LibraryModel;

namespace Dalamud.Plugin.Internal.Loader;

[DebuggerDisplay("'{Name}' ({_mainAssemblyPath})")]
internal class ManagedLoadContext : AssemblyLoadContext
{
	private readonly string basePath;

	private readonly string mainAssemblyPath;

	private readonly IReadOnlyDictionary<string, ManagedLibrary> managedAssemblies;

	private readonly IReadOnlyDictionary<string, NativeLibrary> nativeLibraries;

	private readonly IReadOnlyCollection<string> privateAssemblies;

	private readonly List<string> defaultAssemblies;

	private readonly IReadOnlyCollection<string> additionalProbingPaths;

	private readonly bool preferDefaultLoadContext;

	private readonly string[] resourceRoots;

	private readonly bool loadInMemory;

	private readonly AssemblyLoadContext defaultLoadContext;

	private readonly AssemblyDependencyResolver dependencyResolver;

	private readonly bool shadowCopyNativeLibraries;

	private readonly string unmanagedDllShadowCopyDirectoryPath;

	public ManagedLoadContext(string mainAssemblyPath, IReadOnlyDictionary<string, ManagedLibrary> managedAssemblies, IReadOnlyDictionary<string, NativeLibrary> nativeLibraries, IReadOnlyCollection<string> privateAssemblies, IReadOnlyCollection<string> defaultAssemblies, IReadOnlyCollection<string> additionalProbingPaths, IReadOnlyCollection<string> resourceProbingPaths, AssemblyLoadContext defaultLoadContext, bool preferDefaultLoadContext, bool isCollectible, bool loadInMemory, bool shadowCopyNativeLibraries)
		: base(Path.GetFileNameWithoutExtension(mainAssemblyPath), isCollectible)
	{
		ArgumentNullException.ThrowIfNull(resourceProbingPaths, "resourceProbingPaths");
		this.mainAssemblyPath = mainAssemblyPath ?? throw new ArgumentNullException("mainAssemblyPath");
		dependencyResolver = new AssemblyDependencyResolver(mainAssemblyPath);
		basePath = Path.GetDirectoryName(mainAssemblyPath) ?? throw new ArgumentException("Invalid assembly path", "mainAssemblyPath");
		this.managedAssemblies = managedAssemblies ?? throw new ArgumentNullException("managedAssemblies");
		this.privateAssemblies = privateAssemblies ?? throw new ArgumentNullException("privateAssemblies");
		if (defaultAssemblies == null)
		{
			throw new ArgumentNullException("defaultAssemblies");
		}
		this.defaultAssemblies = defaultAssemblies.ToList();
		this.nativeLibraries = nativeLibraries ?? throw new ArgumentNullException("nativeLibraries");
		this.additionalProbingPaths = additionalProbingPaths ?? throw new ArgumentNullException("additionalProbingPaths");
		this.defaultLoadContext = defaultLoadContext;
		this.preferDefaultLoadContext = preferDefaultLoadContext;
		this.loadInMemory = loadInMemory;
		resourceRoots = new string[1] { basePath }.Concat(resourceProbingPaths).ToArray();
		this.shadowCopyNativeLibraries = shadowCopyNativeLibraries;
		unmanagedDllShadowCopyDirectoryPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
		if (shadowCopyNativeLibraries)
		{
			Unloading += (AssemblyLoadContext _) =>
			{
				OnUnloaded();
			};
		}
	}

	public Assembly LoadAssemblyFromFilePath(string path)
	{
		if (!loadInMemory)
		{
			return LoadFromAssemblyPath(path);
		}
		using FileStream assembly = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
		string path2 = Path.ChangeExtension(path, ".pdb");
		if (File.Exists(path2))
		{
			using (FileStream assemblySymbols = File.Open(path2, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				return LoadFromStream(assembly, assemblySymbols);
			}
		}
		return LoadFromStream(assembly);
	}

	protected override Assembly? Load(AssemblyName assemblyName)
	{
		if (assemblyName.Name == null)
		{
			return null;
		}
		if ((preferDefaultLoadContext || defaultAssemblies.Contains(assemblyName.Name)) && !privateAssemblies.Contains(assemblyName.Name))
		{
			try
			{
				Assembly assembly = defaultLoadContext.LoadFromAssemblyName(assemblyName);
				if (assembly != null)
				{
					return assembly;
				}
			}
			catch
			{
			}
		}
		string text = dependencyResolver.ResolveAssemblyToPath(assemblyName);
		if (!string.IsNullOrEmpty(text) && File.Exists(text))
		{
			return LoadAssemblyFromFilePath(text);
		}
		if (!string.IsNullOrEmpty(assemblyName.CultureName) && !string.Equals(assemblyName.CultureName, "neutral"))
		{
			string[] array = resourceRoots;
			foreach (string path in array)
			{
				string path2 = Path.Combine(path, assemblyName.CultureName, assemblyName.Name + ".dll");
				if (File.Exists(path2))
				{
					return LoadAssemblyFromFilePath(path2);
				}
			}
			return null;
		}
		if (managedAssemblies.TryGetValue(assemblyName.Name, out ManagedLibrary value) && value != null)
		{
			if (SearchForLibrary(value, out string path3) && path3 != null)
			{
				return LoadAssemblyFromFilePath(path3);
			}
		}
		else
		{
			string path4 = assemblyName.Name + ".dll";
			foreach (string item in additionalProbingPaths.Prepend(basePath))
			{
				string path5 = Path.Combine(item, path4);
				if (File.Exists(path5))
				{
					return LoadAssemblyFromFilePath(path5);
				}
			}
		}
		return defaultLoadContext.LoadFromAssemblyName(assemblyName);
	}

	protected override nint LoadUnmanagedDll(string unmanagedDllName)
	{
		string text = dependencyResolver.ResolveUnmanagedDllToPath(unmanagedDllName);
		if (!string.IsNullOrEmpty(text) && File.Exists(text))
		{
			return LoadUnmanagedDllFromResolvedPath(text, normalizePath: false);
		}
		string[] nativeLibraryPrefixes = PlatformInformation.NativeLibraryPrefixes;
		foreach (string text2 in nativeLibraryPrefixes)
		{
			if (nativeLibraries.TryGetValue(text2 + unmanagedDllName, out NativeLibrary value))
			{
				if (SearchForLibrary(value, text2, out string path) && path != null)
				{
					return LoadUnmanagedDllFromResolvedPath(path);
				}
				continue;
			}
			string[] nativeLibraryExtensions = PlatformInformation.NativeLibraryExtensions;
			foreach (string text3 in nativeLibraryExtensions)
			{
				if (!unmanagedDllName.EndsWith(text3, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				int length = text3.Length;
				string text4 = unmanagedDllName.Substring(0, unmanagedDllName.Length - length);
				if (nativeLibraries.TryGetValue(text2 + text4, out value))
				{
					if (SearchForLibrary(value, text2, out string path2) && path2 != null)
					{
						return LoadUnmanagedDllFromResolvedPath(path2);
					}
					continue;
				}
				string path3 = text2 + unmanagedDllName + text3;
				string path4 = text2 + unmanagedDllName;
				foreach (string item in additionalProbingPaths.Prepend(basePath))
				{
					string text5 = Path.Combine(item, path3);
					if (File.Exists(text5))
					{
						return LoadUnmanagedDllFromResolvedPath(text5);
					}
					string text6 = Path.Combine(item, path4);
					if (File.Exists(text6))
					{
						return LoadUnmanagedDllFromResolvedPath(text6);
					}
				}
			}
		}
		return base.LoadUnmanagedDll(unmanagedDllName);
	}

	private bool SearchForLibrary(ManagedLibrary library, out string? path)
	{
		string text = Path.Combine(basePath, library.AppLocalPath);
		if (File.Exists(text))
		{
			path = text;
			return true;
		}
		foreach (string additionalProbingPath in additionalProbingPaths)
		{
			string text2 = Path.Combine(additionalProbingPath, library.AdditionalProbingPath);
			if (File.Exists(text2))
			{
				path = text2;
				return true;
			}
		}
		string[] managedAssemblyExtensions = PlatformInformation.ManagedAssemblyExtensions;
		foreach (string text3 in managedAssemblyExtensions)
		{
			string text4 = Path.Combine(basePath, library.Name.Name + text3);
			if (File.Exists(text4))
			{
				path = text4;
				return true;
			}
		}
		path = null;
		return false;
	}

	private bool SearchForLibrary(NativeLibrary library, string prefix, out string? path)
	{
		string[] nativeLibraryExtensions = PlatformInformation.NativeLibraryExtensions;
		foreach (string text in nativeLibraryExtensions)
		{
			string text2 = Path.Combine(basePath, prefix + library.Name + text);
			if (File.Exists(text2))
			{
				path = text2;
				return true;
			}
		}
		string text3 = Path.Combine(basePath, library.AppLocalPath);
		if (File.Exists(text3))
		{
			path = text3;
			return true;
		}
		foreach (string additionalProbingPath in additionalProbingPaths)
		{
			string text4 = Path.Combine(additionalProbingPath, library.AdditionalProbingPath);
			if (File.Exists(text4))
			{
				path = text4;
				return true;
			}
		}
		path = null;
		return false;
	}

	private nint LoadUnmanagedDllFromResolvedPath(string unmanagedDllPath, bool normalizePath = true)
	{
		if (normalizePath)
		{
			unmanagedDllPath = Path.GetFullPath(unmanagedDllPath);
		}
		if (!shadowCopyNativeLibraries)
		{
			return LoadUnmanagedDllFromPath(unmanagedDllPath);
		}
		return LoadUnmanagedDllFromShadowCopy(unmanagedDllPath);
	}

	private nint LoadUnmanagedDllFromShadowCopy(string unmanagedDllPath)
	{
		string unmanagedDllPath2 = CreateShadowCopy(unmanagedDllPath);
		return LoadUnmanagedDllFromPath(unmanagedDllPath2);
	}

	private string CreateShadowCopy(string dllPath)
	{
		Directory.CreateDirectory(unmanagedDllShadowCopyDirectoryPath);
		string fileName = Path.GetFileName(dllPath);
		string text = Path.Combine(unmanagedDllShadowCopyDirectoryPath, fileName);
		if (!File.Exists(text))
		{
			File.Copy(dllPath, text);
		}
		return text;
	}

	private void OnUnloaded()
	{
		if (!shadowCopyNativeLibraries || !Directory.Exists(unmanagedDllShadowCopyDirectoryPath))
		{
			return;
		}
		try
		{
			Directory.Delete(unmanagedDllShadowCopyDirectoryPath, recursive: true);
		}
		catch (Exception)
		{
		}
	}
}
