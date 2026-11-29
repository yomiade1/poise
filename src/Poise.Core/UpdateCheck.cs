using System.Text.Json;

namespace Poise;

// Looking for a newer version. SCAFFOLDING ONLY: Poise promises no network requests, and this version makes
// none. Nothing here is called by the app, no implementation of IUpdateSource that touches the network is
// shipped, and the setting (Preferences.UpdateCheck) is off and not shown anywhere. What exists is the shape
// a check must have if the owner decides to offer one, and the rules it must keep, with tests:
//
//   - off unless the user turned it on, and never when policy says DisableUpdateCheck;
//   - at most one request per check: one HTTPS GET of a small version manifest, nothing else, no identifiers;
//   - the manifest is used only if it verifies (a signature or a pinned hash: IManifestVerifier);
//   - it only ever reports that a version exists and where its page is. It never downloads or installs.
public interface IUpdateSource
{
    // The bytes of the version manifest, or null when it could not be had. One request.
    Task<byte[]?> Fetch(Uri manifest, CancellationToken cancel);
}
public interface IManifestVerifier
{
    // Whether these bytes are a manifest the publisher made.
    bool Verify(byte[] manifest);
}
// Used until a real verifier exists: nothing verifies, so nothing is ever reported.
public sealed class NoVerifier : IManifestVerifier { public bool Verify(byte[] manifest) => false; }

public enum UpdateOutcome { Off, ManagedOff, Unreachable, Unverified, Invalid, UpToDate, Available }
public sealed record UpdateResult(UpdateOutcome Outcome, string? Version = null, Uri? Page = null);

public static class UpdateCheck
{
    public const int MaxManifestBytes = 16 * 1024;
    // Whether the setting is shown at all. Not in this version; never when policy turns the check off.
    public static bool Offered(PolicySettings policy) => false;
    public static bool Allowed(Preferences preferences, PolicySettings policy) => preferences.UpdateCheck && !policy.DisableUpdateCheck;

    // The manifest: { "version": "0.7.0", "page": "https://…" }. Anything else in it is ignored.
    public static async Task<UpdateResult> Run(Preferences preferences, PolicySettings policy, Uri manifest, string current, IUpdateSource source, IManifestVerifier verifier, CancellationToken cancel = default)
    {
        if (policy.DisableUpdateCheck) return new(UpdateOutcome.ManagedOff);
        if (!preferences.UpdateCheck) return new(UpdateOutcome.Off);
        if (manifest.Scheme != Uri.UriSchemeHttps) return new(UpdateOutcome.Invalid);
        byte[]? bytes;
        try { bytes = await source.Fetch(manifest, cancel).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or InvalidOperationException) { return new(UpdateOutcome.Unreachable); }
        if (bytes == null) return new(UpdateOutcome.Unreachable);
        if (bytes.Length == 0 || bytes.Length > MaxManifestBytes) return new(UpdateOutcome.Invalid);
        // Nothing in the manifest is looked at before it verifies.
        if (!verifier.Verify(bytes)) return new(UpdateOutcome.Unverified);
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.String || !Version.TryParse(v.GetString(), out var offered) || !Version.TryParse(current, out var have)) return new(UpdateOutcome.Invalid);
            if (offered <= have) return new(UpdateOutcome.UpToDate, offered.ToString());
            // The page to read about it. Only an https address is passed on; the app would open it in the browser.
            Uri? page = doc.RootElement.TryGetProperty("page", out var p) && p.ValueKind == JsonValueKind.String && Uri.TryCreate(p.GetString(), UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps ? parsed : null;
            return new(UpdateOutcome.Available, offered.ToString(), page);
        }
        catch (JsonException) { return new(UpdateOutcome.Invalid); }
    }
}
