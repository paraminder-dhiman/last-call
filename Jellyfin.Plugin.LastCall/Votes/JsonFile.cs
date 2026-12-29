using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LastCall.Votes;

/// <summary>
/// Keeps one small file in Jellyfin's data folder, outside the plugin's own folder, so updates and restarts leave it alone.
/// </summary>
public abstract class JsonFile<T>(string file, ILogger logger)
    where T : class, new()
{
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private readonly Lock _lock = new();
    private T? _data;

    /// <summary>What is stored now. Read it, never change it.</summary>
    public T Read()
    {
        lock (_lock)
        {
            return _data ??= Load();
        }
    }

    /// <summary>Changes a copy, writes it, and only then uses it. If the disk is full, nothing has changed.</summary>
    public TResult Change<TResult>(Func<T, TResult> change)
    {
        lock (_lock)
        {
            var before = JsonSerializer.SerializeToUtf8Bytes(Read(), _json);
            var copy = JsonSerializer.Deserialize<T>(before)!;
            var result = change(copy);
            var after = JsonSerializer.SerializeToUtf8Bytes(copy, _json);
            if (!after.AsSpan().SequenceEqual(before) || !File.Exists(file))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var fresh = file + ".new";
                File.WriteAllBytes(fresh, after);
                File.Move(fresh, file, true);
            }

            _data = copy;
            return result;
        }
    }

    private T Load()
    {
        if (!File.Exists(file))
        {
            return new T();
        }

        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllBytes(file)) ?? new T();
        }
        catch (JsonException e)
        {
            // Never write over a file that can't be read. Someone may still save what is in it.
            var aside = file + ".broken-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
            File.Move(file, aside, true);
            logger.LogError(e, "Last Call could not read {File}. It is kept as {Aside}, and a new one starts empty.", Path.GetFileName(file), aside);
            return new T();
        }
    }
}
