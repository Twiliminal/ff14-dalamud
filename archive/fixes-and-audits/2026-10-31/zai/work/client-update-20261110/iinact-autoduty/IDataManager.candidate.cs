using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game;
using Lumina;
using Lumina.Data;
using Lumina.Excel;

namespace Dalamud.Plugin.Services;

public interface IDataManager : IDalamudService
{
	ClientLanguage Language { get; }

	GameData GameData { get; }

	ExcelModule Excel { get; }

	bool HasModifiedGameDataFiles { get; }

	ExcelSheet<T> GetExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelRow<T>;

	SubrowExcelSheet<T> GetSubrowExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelSubrow<T>;

	FileResource? GetFile(string path);

	T? GetFile<T>(string path) where T : FileResource;

	Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken) where T : FileResource;

	bool FileExists(string path);
}
