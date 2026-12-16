using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Interface.Textures.Internal;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Networking.Http;
using Dalamud.Plugin.Internal.Types;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Storage.Assets;
using Dalamud.Utility;
using Serilog;

namespace Dalamud.Interface.Internal.Windows;

[ServiceManager.EarlyLoadedService]
internal class PluginImageCache : IInternalDisposableService, IServiceType
{
	private record LoadedIcon(IDalamudTextureWrap Texture, DateTime LoadedSince);

	public const int PluginImageWidth = 730;

	public const int PluginImageHeight = 380;

	public const int PluginIconWidth = 512;

	public const int PluginIconHeight = 512;

	private const string MainRepoDip17IconUrl = "https://s3test.ffxiv.wang/plugindistd17/{0}/{1}/images/{2}";

	private const string MainRepoGlobalDip17ImageUrl = "https://raw.githubusercontent.com/goatcorp/PluginDistD17/main/{0}/{1}/images/{2}";

	private const string MainRepoCnDip17ImageUrl = "https://raw.githubusercontent.com/ottercorp/PluginDistD17/main/{0}/{1}/images/{2}";

	[ServiceManager.ServiceDependency]
	private readonly HappyHttpClient happyHttpClient = Service<HappyHttpClient>.Get();

	[ServiceManager.ServiceDependency]
	private readonly DalamudAssetManager dalamudAssetManager = Service<DalamudAssetManager>.Get();

	private readonly BlockingCollection<Tuple<ulong, Func<Task>>> downloadQueue = new BlockingCollection<Tuple<ulong, Func<Task>>>();

	private readonly BlockingCollection<Func<Task>> loadQueue = new BlockingCollection<Func<Task>>();

	private readonly CancellationTokenSource cancelToken = new CancellationTokenSource();

	private readonly Task downloadTask;

	private readonly Task loadTask;

	private readonly ConcurrentDictionary<string, LoadedIcon?> pluginIconMap = new ConcurrentDictionary<string, LoadedIcon>();

	private readonly ConcurrentDictionary<string, IDalamudTextureWrap?[]?> pluginImagesMap = new ConcurrentDictionary<string, IDalamudTextureWrap[]>();

	public IDalamudTextureWrap EmptyTexture => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.Empty4X4);

	public IDalamudTextureWrap DisabledIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.DisabledIcon, EmptyTexture);

	public IDalamudTextureWrap OutdatedInstallableIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.OutdatedInstallableIcon, EmptyTexture);

	public IDalamudTextureWrap DefaultIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.DefaultIcon, EmptyTexture);

	public IDalamudTextureWrap TroubleIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.TroubleIcon, EmptyTexture);

	public IDalamudTextureWrap DevPluginIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.DevPluginIcon, EmptyTexture);

	public IDalamudTextureWrap UpdateIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.UpdateIcon, EmptyTexture);

	public IDalamudTextureWrap InstalledIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.InstalledIcon, EmptyTexture);

	public IDalamudTextureWrap ThirdIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.ThirdIcon, EmptyTexture);

	public IDalamudTextureWrap ThirdInstalledIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.ThirdInstalledIcon, EmptyTexture);

	public IDalamudTextureWrap CorePluginIcon => dalamudAssetManager.GetDalamudTextureWrap(DalamudAsset.LogoSmall, EmptyTexture);

	[ServiceManager.ServiceConstructor]
	private PluginImageCache()
	{
		downloadTask = Task.Factory.StartNew(() => DownloadTask(8), TaskCreationOptions.LongRunning);
		loadTask = Task.Factory.StartNew(() => LoadTask(Environment.ProcessorCount), TaskCreationOptions.LongRunning);
	}

	void IInternalDisposableService.DisposeService()
	{
		cancelToken.Cancel();
		downloadQueue.CompleteAdding();
		loadQueue.CompleteAdding();
		if (!Task.WaitAll(new Task[2] { loadTask, downloadTask }, 4000))
		{
			Log.Error("Plugin Image download/load thread has not cancelled in time");
		}
		cancelToken.Dispose();
		downloadQueue.Dispose();
		loadQueue.Dispose();
		foreach (LoadedIcon value in pluginIconMap.Values)
		{
			value?.Texture.Dispose();
		}
		foreach (IDalamudTextureWrap[] value2 in pluginImagesMap.Values)
		{
			IDalamudTextureWrap[] array = value2;
			for (int i = 0; i < array.Length; i++)
			{
				array[i]?.Dispose();
			}
		}
		pluginIconMap.Clear();
		pluginImagesMap.Clear();
	}

	public void ClearIconCache()
	{
		pluginIconMap.Clear();
		pluginImagesMap.Clear();
	}

	public bool TryGetIcon(LocalPlugin? plugin, IPluginManifest manifest, bool isThirdParty, out IDalamudTextureWrap? iconTexture, out DateTime? loadedSince)
	{
		ArgumentNullException.ThrowIfNull(manifest, "manifest");
		iconTexture = null;
		loadedSince = null;
		string key = plugin?.EffectiveWorkingPluginId.ToString() ?? manifest.InternalName;
		if (!pluginIconMap.TryAdd(key, null))
		{
			LoadedIcon loadedIcon = pluginIconMap[key];
			if (loadedIcon != null)
			{
				iconTexture = loadedIcon.Texture;
				loadedSince = loadedIcon.LoadedSince;
			}
			return true;
		}
		ulong requestedFrame = Service<DalamudInterface>.GetNullable()?.FrameCount ?? 0;
		Task.Run(async () =>
		{
			try
			{
				IDalamudTextureWrap dalamudTextureWrap = await DownloadPluginIconAsync(plugin, manifest, isThirdParty, requestedFrame);
				if (dalamudTextureWrap != null)
				{
					pluginIconMap[key] = new LoadedIcon(dalamudTextureWrap, DateTime.Now);
				}
			}
			catch (Exception exception)
			{
				Log.Error(exception, "An unexpected error occurred with the icon for " + manifest.InternalName);
			}
		});
		return false;
	}

	public bool TryGetImages(LocalPlugin? plugin, IPluginManifest manifest, bool isThirdParty, out IDalamudTextureWrap?[] imageTextures)
	{
		ArgumentNullException.ThrowIfNull(manifest, "manifest");
		if (!pluginImagesMap.TryAdd(manifest.InternalName, null))
		{
			IDalamudTextureWrap[] array = pluginImagesMap[manifest.InternalName];
			imageTextures = array ?? Array.Empty<IDalamudTextureWrap>();
			return true;
		}
		IDalamudTextureWrap?[] target = new IDalamudTextureWrap[5];
		pluginImagesMap[manifest.InternalName] = target;
		imageTextures = target;
		ulong requestedFrame = Service<DalamudInterface>.GetNullable()?.FrameCount ?? 0;
		Task.Run(async () =>
		{
			try
			{
				await DownloadPluginImagesAsync(target, plugin, manifest, isThirdParty, requestedFrame);
			}
			catch (Exception exception)
			{
				Log.Error(exception, "An unexpected error occurred with the images for " + manifest.InternalName);
			}
		});
		return false;
	}

	private async Task<IDalamudTextureWrap?> TryLoadImage(byte[]? bytes, string name, string? loc, IPluginManifest manifest, int maxWidth, int maxHeight, bool requireSquare)
	{
		if (bytes == null)
		{
			return null;
		}
		TextureManager textureManager = await Service<TextureManager>.GetAsync();
		IDalamudTextureWrap dalamudTextureWrap;
		try
		{
			dalamudTextureWrap = await textureManager.CreateFromImageAsync(bytes, $"{"PluginImageCache"}({name} for {manifest.InternalName} at {loc})");
		}
		catch (Exception exception)
		{
			Log.Error(exception, $"Could not load {name} for {manifest.InternalName} at {loc}");
			return null;
		}
		if (dalamudTextureWrap.Width > maxWidth || dalamudTextureWrap.Height > maxHeight)
		{
			Log.Error($"Plugin {name} for {manifest.InternalName} at {loc} was larger than the maximum allowed resolution ({dalamudTextureWrap.Width}x{dalamudTextureWrap.Height} > {maxWidth}x{maxHeight}).");
			dalamudTextureWrap.Dispose();
			return null;
		}
		if (requireSquare && dalamudTextureWrap.Height != dalamudTextureWrap.Width)
		{
			Log.Error($"Plugin {name} for {manifest.InternalName} at {loc} was not square.");
			dalamudTextureWrap.Dispose();
			return null;
		}
		return dalamudTextureWrap;
	}

	private Task<T> RunInDownloadQueue<T>(Func<Task<T>> func, ulong requestedFrame)
	{
		TaskCompletionSource<T> tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		downloadQueue.Add(Tuple.Create<ulong, Func<Task>>(requestedFrame, async () =>
		{
			try
			{
				TaskCompletionSource<T> taskCompletionSource = tcs;
				taskCompletionSource.SetResult(await func());
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		}));
		return tcs.Task;
	}

	private Task<T> RunInLoadQueue<T>(Func<Task<T>> func)
	{
		TaskCompletionSource<T> tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		loadQueue.Add(async () =>
		{
			try
			{
				TaskCompletionSource<T> taskCompletionSource = tcs;
				taskCompletionSource.SetResult(await func());
			}
			catch (Exception exception)
			{
				tcs.SetException(exception);
			}
		});
		return tcs.Task;
	}

	private async Task DownloadTask(int concurrency)
	{
		CancellationToken token = cancelToken.Token;
		List<Task> runningTasks = new List<Task>();
		List<Tuple<ulong, Func<Task>>> pendingFuncs = new List<Tuple<ulong, Func<Task>>>();
		while (true)
		{
			try
			{
				token.ThrowIfCancellationRequested();
				if (pendingFuncs.Count == 0)
				{
					if (!downloadQueue.TryTake(out Tuple<ulong, Func<Task>> item, -1, token))
					{
						return;
					}
					pendingFuncs.Add(item);
				}
				token.ThrowIfCancellationRequested();
				Tuple<ulong, Func<Task>> item2;
				while (downloadQueue.TryTake(out item2, 0, token))
				{
					pendingFuncs.Add(item2);
				}
				pendingFuncs = pendingFuncs.OrderBy((Tuple<ulong, Func<Task>> x) => x.Item1).ToList();
				ulong item3 = pendingFuncs.Last().Item1;
				while (pendingFuncs.Count != 0 && pendingFuncs.Last().Item1 == item3)
				{
					token.ThrowIfCancellationRequested();
					while (runningTasks.Count >= concurrency)
					{
						await Task.WhenAny(runningTasks);
						runningTasks.RemoveAll((Task task) => task.IsCompleted);
					}
					token.ThrowIfCancellationRequested();
					runningTasks.Add(Task.Run(pendingFuncs.Last().Item2, token));
					pendingFuncs.RemoveAt(pendingFuncs.Count - 1);
				}
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception exception)
			{
				Log.Error(exception, "An unhandled exception occurred in the plugin image downloader");
			}
			while (runningTasks.Count >= concurrency)
			{
				await Task.WhenAny(runningTasks);
				runningTasks.RemoveAll((Task task) => task.IsCompleted);
			}
		}
		await Task.WhenAll(runningTasks);
		Log.Debug("Plugin image downloader has shutdown");
	}

	private async Task LoadTask(int concurrency)
	{
		CancellationToken token = cancelToken.Token;
		List<Task> runningTasks = new List<Task>();
		while (true)
		{
			try
			{
				token.ThrowIfCancellationRequested();
				while (runningTasks.Count >= concurrency)
				{
					await Task.WhenAny(runningTasks);
					runningTasks.RemoveAll((Task task) => task.IsCompleted);
				}
				if (!loadQueue.TryTake(out Func<Task> item, -1, token))
				{
					return;
				}
				runningTasks.Add(Task.Run(item, token));
			}
			catch (OperationCanceledException)
			{
				break;
			}
			catch (Exception exception)
			{
				Log.Error(exception, "An unhandled exception occurred in the plugin image loader");
			}
		}
		await Task.WhenAll(runningTasks);
		Log.Debug("Plugin image loader has shutdown");
	}

	private async Task<IDalamudTextureWrap?> DownloadPluginIconAsync(LocalPlugin? plugin, IPluginManifest manifest, bool isThirdParty, ulong requestedFrame)
	{
		if (plugin != null && plugin.IsDev)
		{
			FileInfo file = GetPluginIconFileInfo(plugin);
			if (file != null)
			{
				Log.Verbose("Fetching icon for " + manifest.InternalName + " from " + file.FullName);
				byte[] fileBytes = await RunInDownloadQueue(() => File.ReadAllBytesAsync(file.FullName), requestedFrame);
				IDalamudTextureWrap dalamudTextureWrap = await RunInLoadQueue(() => TryLoadImage(fileBytes, "icon", file.FullName, manifest, 512, 512, requireSquare: true));
				if (dalamudTextureWrap != null)
				{
					Log.Verbose("Plugin icon for " + manifest.InternalName + " loaded from disk");
					return dalamudTextureWrap;
				}
			}
			isThirdParty = true;
		}
		string url = GetPluginIconUrl(manifest, isThirdParty);
		if (url.IsNullOrEmpty())
		{
			Log.Verbose("Plugin icon for " + manifest.InternalName + " is not available");
			return null;
		}
		Log.Verbose("Downloading icon for " + manifest.InternalName + " from " + url);
		byte[] bytes = await RunInDownloadQueue(async () =>
		{
			HttpResponseMessage httpResponseMessage = await happyHttpClient.SharedHttpClient.GetAsync(url);
			if (httpResponseMessage.StatusCode == HttpStatusCode.NotFound)
			{
				return (byte[]?)null;
			}
			httpResponseMessage.EnsureSuccessStatusCode();
			return await httpResponseMessage.Content.ReadAsByteArrayAsync();
		}, requestedFrame);
		if (bytes == null)
		{
			return null;
		}
		IDalamudTextureWrap dalamudTextureWrap2 = await RunInLoadQueue(() => TryLoadImage(bytes, "icon", url, manifest, 512, 512, requireSquare: true));
		if (dalamudTextureWrap2 != null)
		{
			Log.Verbose("Plugin icon for " + manifest.InternalName + " loaded");
		}
		return dalamudTextureWrap2;
	}

	private async Task DownloadPluginImagesAsync(IDalamudTextureWrap?[] pluginImages, LocalPlugin? plugin, IPluginManifest manifest, bool isThirdParty, ulong requestedFrame)
	{
		if (plugin != null && plugin.IsDev)
		{
			List<Task> list = new List<Task>();
			List<FileInfo> list2 = (from x in GetPluginImageFileInfos(plugin)
				where x?.Exists ?? false
				select (x)).ToList();
			for (int num = 0; num < list2.Count && num < pluginImages.Length; num++)
			{
				FileInfo file = list2[num];
				int i2 = num;
				list.Add(Task.Run(async () =>
				{
					byte[] bytes = await RunInDownloadQueue(() => File.ReadAllBytesAsync(file.FullName), requestedFrame);
					IDalamudTextureWrap dalamudTextureWrap = await RunInLoadQueue(() => TryLoadImage(bytes, $"image{i2 + 1}", file.FullName, manifest, 730, 380, requireSquare: false));
					if (dalamudTextureWrap != null)
					{
						Log.Verbose($"Plugin image{i2 + 1} for {manifest.InternalName} loaded from disk");
						pluginImages[i2] = dalamudTextureWrap;
					}
				}));
			}
			try
			{
				await Task.WhenAll(list);
			}
			catch (Exception exception)
			{
				Log.Error(exception, "Failed to load at least one plugin image from filesystem");
			}
			if (pluginImages.Any((IDalamudTextureWrap x) => x != null))
			{
				return;
			}
			isThirdParty = true;
		}
		List<List<string>> pluginImageUrlCandidates = GetPluginImageUrlCandidates(manifest, isThirdParty);
		if (pluginImageUrlCandidates.All((List<string> x) => x.Count == 0))
		{
			Log.Verbose("Images for " + manifest.InternalName + " are not available");
			return;
		}
		List<Task> list3 = new List<Task>();
		for (int num2 = 0; num2 < pluginImageUrlCandidates.Count && num2 < pluginImages.Length; num2++)
		{
			int i3 = num2;
			List<string> candidates = pluginImageUrlCandidates[num2];
			if (candidates.Count == 0)
			{
				continue;
			}
			list3.Add(Task.Run(async () =>
			{
				byte[] bytes = null;
				string loadedUrl = null;
				foreach (string url in candidates)
				{
					Log.Verbose($"Downloading image{i3 + 1} for {manifest.InternalName} from {url}");
					try
					{
						bytes = await RunInDownloadQueue(async () =>
						{
							HttpClient sharedHttpClient = happyHttpClient.SharedHttpClient;
							using HttpResponseMessage data = await sharedHttpClient.GetAsync(url);
							if (data.StatusCode == HttpStatusCode.NotFound)
							{
								return (byte[]?)null;
							}
							data.EnsureSuccessStatusCode();
							return await data.Content.ReadAsByteArrayAsync();
						}, requestedFrame);
					}
					catch (HttpRequestException exception3)
					{
						Log.Warning(exception3, $"Failed to download image{i3 + 1} for {manifest.InternalName} from {url}");
						continue;
					}
					if (bytes != null)
					{
						loadedUrl = url;
						break;
					}
				}
				if (bytes != null)
				{
					IDalamudTextureWrap dalamudTextureWrap = await TryLoadImage(bytes, $"image{i3 + 1}", loadedUrl, manifest, 730, 380, requireSquare: false);
					if (dalamudTextureWrap != null)
					{
						Log.Verbose($"Image{i3 + 1} for {manifest.InternalName} loaded");
						pluginImages[i3] = dalamudTextureWrap;
					}
				}
			}));
		}
		try
		{
			await Task.WhenAll(list3);
		}
		catch (Exception exception2)
		{
			Log.Error(exception2, "Failed to load at least one plugin image from network.");
		}
	}

	private string? GetPluginIconUrl(IPluginManifest manifest, bool isThirdParty)
	{
		if (isThirdParty || !manifest.IconUrl.IsNullOrEmpty())
		{
			return manifest.IconUrl;
		}
		if (manifest.Dip17Channel.IsNullOrEmpty())
		{
			return null;
		}
		return StringExtensions.Format("https://s3test.ffxiv.wang/plugindistd17/{0}/{1}/images/{2}", manifest.Dip17Channel, manifest.InternalName, "icon.png");
	}

	private List<List<string>> GetPluginImageUrlCandidates(IPluginManifest manifest, bool isThirdParty)
	{
		List<string> imageUrls = manifest.ImageUrls;
		if (imageUrls != null && imageUrls.Count > 5)
		{
			Log.Warning("Plugin " + manifest.InternalName + " has too many images");
		}
		List<List<string>> list = (from _ in Enumerable.Range(0, 5)
			select new List<string>()).ToList();
		if (manifest.ImageUrls != null)
		{
			for (int num = 0; num < manifest.ImageUrls.Count && num < list.Count; num++)
			{
				string text = manifest.ImageUrls[num];
				if (Uri.TryCreate(text, UriKind.Absolute, out Uri result) && (result.Scheme == Uri.UriSchemeHttp || result.Scheme == Uri.UriSchemeHttps))
				{
					list[num].Add(text);
				}
			}
		}
		if (isThirdParty)
		{
			return list;
		}
		if (manifest.Dip17Channel.IsNullOrEmpty())
		{
			return list;
		}
		for (int num2 = 0; num2 < list.Count; num2++)
		{
			string text2 = $"image{num2 + 1}.png";
			string item = StringExtensions.Format("https://s3test.ffxiv.wang/plugindistd17/{0}/{1}/images/{2}", manifest.Dip17Channel, manifest.InternalName, text2);
			string item2 = StringExtensions.Format((manifest is RemotePluginManifest { IsCn: not false }) ? "https://raw.githubusercontent.com/ottercorp/PluginDistD17/main/{0}/{1}/images/{2}" : "https://raw.githubusercontent.com/goatcorp/PluginDistD17/main/{0}/{1}/images/{2}", manifest.Dip17Channel, manifest.InternalName, text2);
			if (!list[num2].Contains(item))
			{
				list[num2].Add(item);
			}
			if (!list[num2].Contains(item2))
			{
				list[num2].Add(item2);
			}
		}
		return list;
	}

	private FileInfo? GetPluginIconFileInfo(LocalPlugin? plugin)
	{
		DirectoryInfo directoryInfo = plugin?.DllFile.Directory;
		if (directoryInfo == null)
		{
			return null;
		}
		FileInfo fileInfo = new FileInfo(Path.Combine(directoryInfo.FullName, "images", "icon.png"));
		if (fileInfo.Exists)
		{
			return fileInfo;
		}
		return null;
	}

	private List<FileInfo?> GetPluginImageFileInfos(LocalPlugin? plugin)
	{
		List<FileInfo> list = new List<FileInfo>();
		DirectoryInfo directoryInfo = plugin?.DllFile.Directory;
		if (directoryInfo == null)
		{
			return list;
		}
		for (int i = 1; i <= 5; i++)
		{
			FileInfo fileInfo = new FileInfo(Path.Combine(directoryInfo.FullName, "images", $"image{i}.png"));
			if (fileInfo.Exists)
			{
				list.Add(fileInfo);
			}
			else
			{
				list.Add(null);
			}
		}
		return list;
	}
}
