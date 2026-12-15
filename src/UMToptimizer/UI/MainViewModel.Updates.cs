using UMToptimizer.Core;

namespace UMToptimizer.UI;

/// <summary>
/// Güncelleme bildirimi. Açılışta (kullanıcı kapatmadıysa) sessizce denetler; yeni sürüm varsa sayfanın üstünde
/// kapatılabilir bir şerit gösterir. Uygulama hiçbir şey indirmez: kullanıcıyı GitHub sürüm sayfasına götürür,
/// kurulum dosyasını oradan kendisi indirir.
/// </summary>
public sealed partial class MainViewModel
{
    private AppSettings _settings = new();

    public Command CheckUpdatesCommand { get; private set; } = null!;
    public Command OpenUpdateCommand { get; private set; } = null!;
    public Command SkipUpdateCommand { get; private set; } = null!;
    public Command DismissUpdateCommand { get; private set; } = null!;

    public string VersionText => $"Sürüm {_backend.AppVersion}";

    private ReleaseInfo? _update;
    /// <summary>Gösterilen yeni sürüm; null ise şerit gizlidir.</summary>
    public ReleaseInfo? Update
    {
        get => _update;
        private set { if (Set(ref _update, value)) { Raise(nameof(UpdateText)); Raise(nameof(UpdateButtonText)); } }
    }

    public string UpdateText => _update is null ? "" : $"UMToptimizer {_update.Version} yayımlandı. Şu an {_backend.AppVersion} kullanıyorsun.";

    public string UpdateButtonText => _update is null ? "Güncellemeleri denetle" : $"Yeni sürüm: {_update.Version}";

    private bool _updateChecking;
    public bool UpdateChecking { get => _updateChecking; private set => Set(ref _updateChecking, value); }

    private string? _updateStatus;
    /// <summary>Elle denetimin sonucu ("en son sürüm", hata). Otomatik denetim bunu hiç değiştirmez.</summary>
    public string? UpdateStatus { get => _updateStatus; private set => Set(ref _updateStatus, value); }

    public bool AutoCheckUpdates
    {
        get => _settings.AutoCheckUpdates;
        set
        {
            if (_settings.AutoCheckUpdates == value) return;
            var previous = _settings;
            _settings = new AppSettings { AutoCheckUpdates = value, SkippedVersion = previous.SkippedVersion };
            if (!SaveSettings()) _settings = previous;
            Raise(nameof(AutoCheckUpdates));
        }
    }

    private void InitUpdates()
    {
        try { _settings = _backend.LoadSettings(); }
        catch (Exception e) { CrashLog.Write("Settings", e); }

        CheckUpdatesCommand = new(() => Safe(() => CheckUpdatesAsync(manual: true)));
        OpenUpdateCommand = new(() => Try(() => { if (_update is not null) _backend.OpenPage(_update.Page); }));
        SkipUpdateCommand = new(() =>
        {
            if (_update is null) return;
            var previous = _settings;
            _settings = new AppSettings { AutoCheckUpdates = previous.AutoCheckUpdates, SkippedVersion = _update.Version.ToString() };
            if (SaveSettings()) Update = null; else _settings = previous;
        });
        DismissUpdateCommand = new(() => Update = null);
    }

    private void StartUpdateCheck()
    {
        if (_settings.AutoCheckUpdates) Safe(() => CheckUpdatesAsync(manual: false));
    }

    private bool _reportPending;

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (UpdateChecking)
        {
            // Açılıştaki denetim sürerken düğmeye basıldı: o denetimin sonucu gösterilir.
            if (manual) { _reportPending = true; UpdateStatus = "Denetleniyor…"; }
            return;
        }
        UpdateChecking = true;
        if (manual) UpdateStatus = "Denetleniyor…";
        try
        {
            var latest = await _backend.LatestReleaseAsync(_life.Token);
            manual |= _reportPending;
            // Elle denetimde, daha önce atlanan sürüm de gösterilir: kullanıcı özellikle sordu.
            var skipped = manual ? null : _settings.SkippedVersion;
            if (latest is not null && Updates.ShouldOffer(latest, _backend.AppVersion, skipped))
            {
                Update = latest;
                if (manual) UpdateStatus = null;
            }
            else if (manual) UpdateStatus = $"En son sürümü kullanıyorsun ({_backend.AppVersion}).";
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested) { }
        catch (UserException e)
        {
            if (manual || _reportPending) UpdateStatus = e.Message;
            else CrashLog.Write("UpdateCheck", e);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Beklenmeyen hata da arka plandaki denetimde sessiz kalır; elle denetimde kısa bir durum yazısı gösterilir.
            CrashLog.Write("UpdateCheck", e);
            if (manual || _reportPending) UpdateStatus = "Güncellemeler denetlenemedi. Daha sonra tekrar dene.";
        }
        finally { UpdateChecking = false; _reportPending = false; }
    }

    private bool SaveSettings()
    {
        try { _backend.SaveSettings(_settings); return true; }
        catch (UserException e) { Notice = new(NoticeKind.Warning, e.Message); return false; }
    }
}
