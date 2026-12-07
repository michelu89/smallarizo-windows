using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Smallarizo.Storage;

public sealed class SettingsFile<T> where T : class, new()
{
    readonly JsonTypeInfo<T> info;
    readonly List<string> pendingKeys = [];
    int depth;

    public SettingsFile(string path, JsonTypeInfo<T> info)
    {
        Path = path;
        this.info = info;
        Data = Load();
    }

    public string Path { get; }

    public T Data { get; }

    public int Writes { get; private set; }

    public event Action<string>? Changed;

    public void Set(string key, Action<T> change)
    {
        change(Data);
        if (!pendingKeys.Contains(key)) pendingKeys.Add(key);
        if (depth == 0) Commit();
    }

    public void Update(Action change)
    {
        depth++;
        try
        {
            change();
        }
        finally
        {
            depth--;
            if (depth == 0 && pendingKeys.Count > 0) Commit();
        }
    }

    void Commit()
    {
        Save();
        var keys = pendingKeys.ToList();
        pendingKeys.Clear();
        foreach (var key in keys) Changed?.Invoke(key);
    }

    T Load()
    {
        try
        {
            if (File.Exists(Path)) return JsonSerializer.Deserialize(File.ReadAllBytes(Path), info) ?? new T();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write("settings unreadable, defaults used");
        }
        return new T();
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var temp = Path + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(Data, info));
            File.Move(temp, Path, true);
            Writes++;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AppLog.Write("settings not saved");
        }
    }
}
