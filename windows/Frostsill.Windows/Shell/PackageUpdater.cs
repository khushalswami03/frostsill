using System.Globalization;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace Frostsill.Windows.Shell;

internal sealed class PackageUpdater
{
    // Fill these in once Frostsill has its own release pages. While they are null, the app makes
    // no update requests and hides the update setting.
    /// <summary>The .appinstaller file for signed MSIX installs.</summary>
    private static readonly Uri? Feed = null;
    /// <summary>A JSON file such as {"version":"0.1.1"} for setup and portable copies.</summary>
    private static readonly Uri? BetaFeed = null;
    /// <summary>The page that the Update menu item opens for setup and portable copies.</summary>
    public static readonly Uri? BetaDownload = null;
    private static readonly HttpClient BetaClient = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 4096
    };
    private const string PackageName = "Frostsill.Desktop";
    private const int NoPackage = 15700;
    private bool checking;
    public bool UsesBetaInstaller { get; } = IsUnpackaged();
    /// <summary>True when this kind of install has somewhere to check for updates.</summary>
    public static bool Configured => IsUnpackaged() ? BetaFeed is not null && BetaDownload is not null : Feed is not null;
    public bool Available { get; private set; }
    public bool Installing { get; private set; }

    public async Task Check()
    {
        if (!Configured || checking || Installing) return;
        checking = true;
        try
        {
            if (UsesBetaInstaller)
            {
                Available = await CheckBeta();
                return;
            }
            var package = Package.Current;
            if (package.Id.Name != PackageName || package.GetAppInstallerInfo()?.Uri != Feed)
            {
                Available = false;
                return;
            }
            var result = await package.CheckUpdateAvailabilityAsync();
            Available = result.Availability is PackageUpdateAvailability.Available or PackageUpdateAvailability.Required;
        }
        catch (Exception error) when (error is InvalidOperationException or COMException or UnauthorizedAccessException)
        {
            Available = false;
        }
        finally
        {
            checking = false;
        }
    }

    internal static bool TryParseReleaseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrEmpty(text) || text != text.Trim()) return false;
        var parts = text.Split('.');
        if (parts.Length is not (3 or 4)) return false;
        int[] nums = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length is 0 or > 5) return false;
            foreach (char c in part)
                if (c is < '0' or > '9') return false;
            if (part.Length > 1 && part[0] == '0') return false;
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ||
                n is < 0 or > 65535)
                return false;
            nums[i] = n;
        }
        version = new Version(nums[0], nums[1], nums[2], nums[3]);
        return true;
    }

    internal static bool IsNewerReleaseVersion(string? candidate, Version? current)
    {
        if (current is null || !TryParseReleaseVersion(candidate, out var next))
            return false;
        var normalizedCurrent = new Version(
            Math.Max(0, current.Major),
            Math.Max(0, current.Minor),
            Math.Max(0, current.Build),
            Math.Max(0, current.Revision));
        return next > normalizedCurrent;
    }

    private static async Task<bool> CheckBeta()
    {
        try
        {
            using var response = await BetaClient.GetAsync(BetaFeed);
            if (!response.IsSuccessStatusCode) return false;
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            var feed = document.RootElement;
            if (feed.ValueKind != JsonValueKind.Object || !feed.TryGetProperty("version", out var value) ||
                value.ValueKind != JsonValueKind.String) return false;
            return IsNewerReleaseVersion(value.GetString(), typeof(PackageUpdater).Assembly.GetName().Version);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException)
        {
            return false;
        }
    }

    public async Task<bool> Install()
    {
        if (Feed is null || !Available || Installing || UsesBetaInstaller) return false;
        Installing = true;
        bool restartRegistered = false;
        bool succeeded = false;
        try
        {
            var package = Package.Current;
            if (package.Id.Name != PackageName || package.GetAppInstallerInfo()?.Uri != Feed) return false;
            // Windows verifies the MSIX publisher and package identity before installing.
            const uint noRestartOnCrashHangOrReboot = 1 | 2 | 8;
            if (RegisterApplicationRestart(null, noRestartOnCrashHangOrReboot) != 0) return false;
            restartRegistered = true;
            var result = await new PackageManager().AddPackageByAppInstallerFileAsync(
                Feed, AddPackageByAppInstallerOptions.ForceTargetAppShutdown, null);
            succeeded = result.ExtendedErrorCode is null;
            return succeeded;
        }
        catch (Exception error) when (error is InvalidOperationException or COMException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            if (restartRegistered && !succeeded)
            {
                try { _ = UnregisterApplicationRestart(); }
                catch (Exception) { }
            }
            Installing = false;
        }
    }

    private static bool IsUnpackaged()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, IntPtr.Zero) == NoPackage;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref uint length, IntPtr packageFullName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterApplicationRestart(string? commandLine, uint flags);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int UnregisterApplicationRestart();
}
