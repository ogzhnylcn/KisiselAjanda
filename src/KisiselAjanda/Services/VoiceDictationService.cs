using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using KisiselAjanda.Data;
using KisiselAjanda.Models;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Whisper.net;

namespace KisiselAjanda.Services;

public record DictationResult(bool Success, string Text, string? ErrorMessage = null);

/// <summary>
/// Local offline Turkish speech-to-text service powered by NAudio (16kHz mono capture) + Whisper.net (GGML).
/// Automatically downloads the selected Whisper model on first use to %LocalAppData%\KisiselAjanda\Models\.
/// </summary>
public sealed class VoiceDictationService : IDisposable
{
    private const long MinValidModelBytes = 10 * 1024 * 1024; // 10 MB sanity floor

    private readonly AppPaths _paths;
    private readonly SettingsStore _settingsStore;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(20) };
    private readonly object _sync = new();

    private WaveInEvent? _waveIn;
    private WaveFileWriter? _writer;
    private string? _recordingTempPath;
    private int _recordingSampleRate = 16000;
    private TaskCompletionSource<bool>? _recordingStoppedTcs;

    private WhisperFactory? _cachedFactory;
    private string? _cachedModelPath;

    public bool IsRecording { get; private set; }
    public bool IsTranscribing { get; private set; }
    public bool IsDownloadingModel { get; private set; }

    public VoiceDictationService(AppPaths paths, SettingsStore settingsStore)
    {
        _paths = paths;
        _settingsStore = settingsStore;
    }

    public static string GetModelFileName(WhisperModelKind kind) => kind switch
    {
        WhisperModelKind.Small => "ggml-small.bin",
        _ => "ggml-base.bin"
    };

    public static string GetModelDownloadUrl(WhisperModelKind kind) => kind switch
    {
        WhisperModelKind.Small => "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin",
        _ => "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin"
    };

    public static string GetModelDisplayName(WhisperModelKind kind) => kind switch
    {
        WhisperModelKind.Small => "Yüksek Doğruluk — Small (~466 MB)",
        _ => "Hızlı — Base (~142 MB)"
    };

    public static string GetModelApproxSizeLabel(WhisperModelKind kind) => kind switch
    {
        WhisperModelKind.Small => "~466 MB",
        _ => "~142 MB"
    };

    public WhisperModelKind SelectedModel => _settingsStore.Load().WhisperModel;

    public string GetModelPath(WhisperModelKind kind)
    {
        _paths.EnsureDirectories();
        return Path.Combine(_paths.ModelsDirectory, GetModelFileName(kind));
    }

    public bool IsModelDownloaded(WhisperModelKind kind)
    {
        var path = GetModelPath(kind);
        return File.Exists(path) && new FileInfo(path).Length >= MinValidModelBytes;
    }

    public string GetModelStatusText(WhisperModelKind kind)
    {
        var path = GetModelPath(kind);
        if (!File.Exists(path)) return "Henüz indirilmedi (ilk kullanımda indirilir)";
        var len = new FileInfo(path).Length;
        if (len < MinValidModelBytes) return "Eksik model dosyası";
        return $"Hazır ({len / (1024.0 * 1024.0):F0} MB • Çevrimdışı)";
    }

    public void DeleteModel(WhisperModelKind kind)
    {
        var path = GetModelPath(kind);
        lock (_sync)
        {
            if (string.Equals(_cachedModelPath, path, StringComparison.OrdinalIgnoreCase))
            {
                _cachedFactory?.Dispose();
                _cachedFactory = null;
                _cachedModelPath = null;
            }
        }
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }

    public async Task<bool> DownloadModelAsync(
        WhisperModelKind kind,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var targetPath = GetModelPath(kind);
        if (IsModelDownloaded(kind))
        {
            progress?.Report(100);
            return true;
        }

        IsDownloadingModel = true;
        var tempPath = targetPath + ".downloading";
        try
        {
            var url = GetModelDownloadUrl(kind);
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("KisiselAjanda/1.2");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            var totalBytes = resp.Content.Headers.ContentLength ?? -1L;
            await using var netStream = await resp.Content.ReadAsStreamAsync(ct);
            await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read), ct);
                    downloaded += read;
                    if (totalBytes > 0)
                        progress?.Report(Math.Clamp(downloaded * 100.0 / totalBytes, 0, 100));
                }
            }

            if (File.Exists(targetPath)) File.Delete(targetPath);
            File.Move(tempPath, targetPath);
            progress?.Report(100);
            return true;
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
        finally
        {
            IsDownloadingModel = false;
        }
    }

    public void StartRecording()
    {
        if (IsRecording) return;
        if (WaveInEvent.DeviceCount <= 0)
            throw new InvalidOperationException("Bilgisayarda aktif bir mikrofon bulunamadı.");

        _recordingTempPath = Path.Combine(Path.GetTempPath(), $"ajanda_rec_{Guid.NewGuid():N}.wav");
        _recordingStoppedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Prefer 16kHz 16-bit mono (native Whisper input); fall back to 44.1kHz if driver rejects 16kHz
        if (!TryStartWaveIn(16000))
        {
            if (!TryStartWaveIn(44100))
                throw new InvalidOperationException("Mikrofon başlatılamadı. Lütfen ses giriş cihazınızı kontrol edin.");
        }

        IsRecording = true;
    }

    private bool TryStartWaveIn(int sampleRate)
    {
        WaveInEvent? waveIn = null;
        WaveFileWriter? writer = null;
        try
        {
            var format = new WaveFormat(sampleRate, 16, 1);
            waveIn = new WaveInEvent
            {
                DeviceNumber = 0,
                WaveFormat = format,
                BufferMilliseconds = 50
            };
            writer = new WaveFileWriter(_recordingTempPath!, format);

            waveIn.DataAvailable += (_, e) =>
            {
                lock (_sync)
                {
                    if (_writer != null && e.BytesRecorded > 0)
                        _writer.Write(e.Buffer, 0, e.BytesRecorded);
                }
            };

            waveIn.RecordingStopped += (_, _) =>
            {
                lock (_sync)
                {
                    _writer?.Dispose();
                    _writer = null;
                    _waveIn?.Dispose();
                    _waveIn = null;
                }
                _recordingStoppedTcs?.TrySetResult(true);
            };

            lock (_sync)
            {
                _waveIn = waveIn;
                _writer = writer;
                _recordingSampleRate = sampleRate;
            }

            waveIn.StartRecording();
            return true;
        }
        catch
        {
            lock (_sync)
            {
                _writer = null;
                _waveIn = null;
            }
            writer?.Dispose();
            waveIn?.Dispose();
            return false;
        }
    }

    public void CancelRecording()
    {
        if (!IsRecording) return;
        IsRecording = false;
        try { _waveIn?.StopRecording(); } catch { }
        CleanupTempFile(_recordingTempPath);
        _recordingTempPath = null;
    }

    public async Task<DictationResult> StopAndTranscribeAsync(CancellationToken ct = default)
    {
        if (!IsRecording)
            return new DictationResult(false, string.Empty, "Aktif ses kaydı yok.");

        IsRecording = false;
        var rawPath = _recordingTempPath;
        _recordingTempPath = null;

        try
        {
            _waveIn?.StopRecording();
            if (_recordingStoppedTcs != null)
                await Task.WhenAny(_recordingStoppedTcs.Task, Task.Delay(2500, ct));
        }
        catch { }

        if (string.IsNullOrEmpty(rawPath) || !File.Exists(rawPath) || new FileInfo(rawPath).Length <= 1024)
        {
            CleanupTempFile(rawPath);
            return new DictationResult(false, string.Empty, "Ses algılanamadı. Lütfen mikrofona konuşarak tekrar dene.");
        }

        string? resampledPath = null;
        IsTranscribing = true;
        try
        {
            var wavForWhisper = rawPath;
            if (_recordingSampleRate != 16000)
            {
                resampledPath = Path.Combine(Path.GetTempPath(), $"ajanda_rec16k_{Guid.NewGuid():N}.wav");
                ResampleTo16kMono(rawPath, resampledPath);
                wavForWhisper = resampledPath;
            }

            var modelKind = SelectedModel;
            var modelPath = GetModelPath(modelKind);
            if (!IsModelDownloaded(modelKind))
                return new DictationResult(false, string.Empty, "Whisper ses modeli henüz indirilmemiş.");

            var text = await Task.Run(() => TranscribeWavFileAsync(wavForWhisper, modelPath, ct), ct);
            if (string.IsNullOrWhiteSpace(text))
                return new DictationResult(false, string.Empty, "Konuşma metne dönüştürülemedi (ses çok kısık veya boş olabilir).");

            return new DictationResult(true, text);
        }
        catch (OperationCanceledException)
        {
            return new DictationResult(false, string.Empty, "Ses dönüştürme iptal edildi.");
        }
        catch (Exception ex)
        {
            return new DictationResult(false, string.Empty, $"Ses dönüştürme hatası: {ex.Message}");
        }
        finally
        {
            IsTranscribing = false;
            CleanupTempFile(rawPath);
            CleanupTempFile(resampledPath);
        }
    }

    private async Task<string> TranscribeWavFileAsync(string wavPath, string modelPath, CancellationToken ct)
    {
        WhisperFactory factory;
        lock (_sync)
        {
            if (_cachedFactory == null || !string.Equals(_cachedModelPath, modelPath, StringComparison.OrdinalIgnoreCase))
            {
                _cachedFactory?.Dispose();
                _cachedFactory = WhisperFactory.FromPath(modelPath);
                _cachedModelPath = modelPath;
            }
            factory = _cachedFactory;
        }

        await using var processor = factory.CreateBuilder()
            .WithLanguage("tr")
            .Build();

        await using var fs = File.OpenRead(wavPath);
        var sb = new StringBuilder();
        await foreach (var segment in processor.ProcessAsync(fs, ct))
        {
            var part = CleanSegmentText(segment.Text);
            if (string.IsNullOrWhiteSpace(part)) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(part);
        }

        return sb.ToString().Trim();
    }

    public static string CleanSegmentText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var cleaned = Regex.Replace(raw, @"\[[^\]]*\]|\([^\)]*\)", string.Empty);
        cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();
        return cleaned;
    }

    private static void ResampleTo16kMono(string inputPath, string outputPath)
    {
        using var reader = new AudioFileReader(inputPath);
        var resampler = new WdlResamplingSampleProvider(reader, 16000);
        ISampleProvider mono = resampler.WaveFormat.Channels == 1
            ? resampler
            : new StereoToMonoSampleProvider(resampler);
        WaveFileWriter.CreateWaveFile16(outputPath, mono);
    }

    private static void CleanupTempFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    public void Dispose()
    {
        CancelRecording();
        lock (_sync)
        {
            _cachedFactory?.Dispose();
            _cachedFactory = null;
            _cachedModelPath = null;
        }
        _http.Dispose();
    }
}
