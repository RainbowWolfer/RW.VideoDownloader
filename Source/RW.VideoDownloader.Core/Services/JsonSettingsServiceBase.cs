using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RW.VideoDownloader.Core.Services;

/// <summary>
/// 基于 System.Text.Json 的原子写盘配置服务基类（对齐模板 JsonSettingsServiceBase）。
/// </summary>
public abstract class JsonSettingsServiceBase<T> where T : class {
	protected static readonly JsonSerializerOptions SerializerOptions = new() {
		WriteIndented = true,
		PropertyNameCaseInsensitive = true,
		Converters = { new JsonStringEnumConverter() }
	};

	private T? model;

	public abstract string FilePath { get; }

	public T Model {
		get => model ??= GetDefaultModel();
		protected set => model = value ?? GetDefaultModel();
	}

	public abstract T GetDefaultModel();

	public virtual void LoadSettings() {
		if (!File.Exists(FilePath)) {
			model = GetDefaultModel();
			return;
		}

		try {
			string json = File.ReadAllText(FilePath);
			Model = JsonSerializer.Deserialize<T>(json, SerializerOptions) ?? GetDefaultModel();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error($"加载配置失败: {FilePath}", ex);
			Model = GetDefaultModel();
		}
	}

	public virtual Task LoadSettingsAsync() => Task.Run(LoadSettings);

	public virtual void SaveSettings() {
		try {
			string? directory = Path.GetDirectoryName(FilePath);
			if (!string.IsNullOrEmpty(directory)) {
				_ = Directory.CreateDirectory(directory);
			}

			string tempPath = $"{FilePath}.tmp";
			string json = JsonSerializer.Serialize(Model, SerializerOptions);
			File.WriteAllText(tempPath, json);
			File.Move(tempPath, FilePath, overwrite: true);
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			AppLog.Error($"保存配置失败: {FilePath}", ex);
		}
	}

	public virtual Task SaveSettingsAsync() => Task.Run(SaveSettings);
}
