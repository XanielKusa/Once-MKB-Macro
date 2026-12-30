using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Self-contained, offline preset sharing encoder and decoder.
/// Format: "OMKB1:" + URL-safe Base64([4B magic "OMKB"][1B version][1B flags][4B uncompressedLen][32B SHA-256][Brotli UTF-8 JSON]).
/// </summary>
public sealed class PresetShareService : IPresetShareService
{
    public const string CodePrefix = "OMKB1:";
    public const int CurrentFormatVersion = 1;
    public const int MaxEncodedCodeLength = 96 * 1024;
    public const int MaxDecompressedJsonBytes = 256 * 1024;
    public const int MaxEmbeddedIconBytes = 24 * 1024;
    public const int MaxMacros = 50;
    public const int MaxEventsPerMacro = 5000;
    public const int MaxFavourites = 100;

    private const int EnvelopeHeaderBytes = 42; // 4 magic + 1 ver + 1 flags + 4 len + 32 sha256
    private static readonly byte[] MagicBytes = "OMKB"u8.ToArray();
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly JsonSerializerOptions ShareJsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        MaxDepth = 16,
        Converters = { new JsonStringEnumConverter() }
    };

    public PresetShareEncodeResult ExportProfile(
        GameProfile profile,
        string? suggestedPlatformName = null,
        string? suggestedTitleRule = null,
        byte[]? iconPngBytes = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            return new PresetShareEncodeResult(false, string.Empty, string.Empty, 0, false, false, "Profile name cannot be empty.");
        }

        var sanitizedConfig = SettingsStoreService.SanitizePresetConfiguration(profile.Configuration);
        var clonedConfig = sanitizedConfig.Clone(regenerateIds: false);

        string? iconBase64 = null;
        var iconIncluded = false;
        var iconOmitted = false;

        if (iconPngBytes is { Length: > 0 })
        {
            if (iconPngBytes.Length <= MaxEmbeddedIconBytes && HasPngSignature(iconPngBytes))
            {
                iconBase64 = Convert.ToBase64String(iconPngBytes);
                iconIncluded = true;
            }
            else
            {
                iconOmitted = true;
            }
        }

        var payload = new SharedPresetPayload
        {
            PayloadVersion = CurrentFormatVersion,
            App = "OnceMKBMacro",
            ProfileName = profile.Name.Trim(),
            Notes = string.IsNullOrWhiteSpace(profile.Notes) ? null : profile.Notes.Trim(),
            SuggestedPlatformName = string.IsNullOrWhiteSpace(suggestedPlatformName) ? null : suggestedPlatformName.Trim(),
            SuggestedTitleRule = string.IsNullOrWhiteSpace(suggestedTitleRule) ? null : suggestedTitleRule.Trim(),
            Keyboard = clonedConfig.Keyboard,
            Mouse = clonedConfig.Mouse,
            Macros = clonedConfig.Macro.Macros.Take(MaxMacros).ToList(),
            Favourites = clonedConfig.Favourites.Take(MaxFavourites).ToList(),
            LastMacroPlaybackMode = clonedConfig.Macro.LastMacroPlaybackMode,
            LastMacroRepeatCount = clonedConfig.Macro.LastMacroRepeatCount,
            LastMacroPlaybackSpeed = MacroDefinition.ClampPlaybackSpeed(clonedConfig.Macro.LastMacroPlaybackSpeed),
            RecordMouseInMacros = clonedConfig.Macro.RecordMouseInMacros,
            ReplayMouseAtRecordedPosition = clonedConfig.Macro.ReplayMouseAtRecordedPosition,
            MouseRecordMode = clonedConfig.Macro.MouseRecordMode,
            MacroCoordinateMode = clonedConfig.Macro.MacroCoordinateMode,
            EmbeddedIconPngBase64 = iconBase64
        };

        var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, ShareJsonOptions);
        if (jsonBytes.Length > MaxDecompressedJsonBytes)
        {
            // Retry without embedded icon if macros/favourites are near limit.
            if (payload.EmbeddedIconPngBase64 is not null)
            {
                payload.EmbeddedIconPngBase64 = null;
                iconIncluded = false;
                iconOmitted = true;
                jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, ShareJsonOptions);
            }

            if (jsonBytes.Length > MaxDecompressedJsonBytes)
            {
                return new PresetShareEncodeResult(
                    false,
                    string.Empty,
                    string.Empty,
                    jsonBytes.Length,
                    false,
                    iconOmitted,
                    "Preset exceeds the maximum portable share size limit.");
            }
        }

        var fullCode = EncodeEnvelope(jsonBytes);
        if (fullCode.Length > MaxEncodedCodeLength && payload.EmbeddedIconPngBase64 is not null)
        {
            payload.EmbeddedIconPngBase64 = null;
            iconIncluded = false;
            iconOmitted = true;
            jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, ShareJsonOptions);
            fullCode = EncodeEnvelope(jsonBytes);
        }

        if (fullCode.Length > MaxEncodedCodeLength)
        {
            return new PresetShareEncodeResult(
                false,
                string.Empty,
                string.Empty,
                jsonBytes.Length,
                false,
                iconOmitted,
                "Encoded preset code exceeds the maximum share length.");
        }

        return new PresetShareEncodeResult(
            true,
            fullCode,
            CreateShortPreview(fullCode),
            jsonBytes.Length,
            iconIncluded,
            iconOmitted,
            null);
    }

    public PresetShareDecodeResult ImportCode(string? rawCode)
    {
        if (string.IsNullOrWhiteSpace(rawCode))
        {
            return Fail("Paste a Once MKB Macro share code first.");
        }

        var normalized = StripWhitespace(rawCode);
        if (normalized.Length > MaxEncodedCodeLength)
        {
            return Fail($"Share code is too large ({normalized.Length:N0} chars; max {MaxEncodedCodeLength:N0}).");
        }

        var colonIndex = normalized.IndexOf(':');
        if (colonIndex <= 4 || !normalized.StartsWith("OMKB", StringComparison.OrdinalIgnoreCase))
        {
            return Fail("Invalid share code format. Expected a Once MKB Macro code starting with 'OMKB1:'.");
        }

        var versionSpan = normalized.AsSpan(4, colonIndex - 4);
        if (!int.TryParse(versionSpan, out var prefixVersion) || prefixVersion <= 0)
        {
            return Fail("Invalid share code version header.");
        }

        if (prefixVersion != CurrentFormatVersion)
        {
            return new PresetShareDecodeResult(
                false,
                null,
                null,
                null,
                null,
                null,
                $"Unsupported share code version (v{prefixVersion}). Please update Once MKB Macro to import this preset.",
                prefixVersion);
        }

        var base64Part = normalized[(colonIndex + 1)..];
        if (string.IsNullOrWhiteSpace(base64Part))
        {
            return Fail("Share code payload is empty.");
        }

        byte[] envelope;
        try
        {
            envelope = FromBase64Url(base64Part);
        }
        catch
        {
            return Fail("Share code contains invalid characters or corrupted Base64 data.");
        }

        if (envelope.Length <= EnvelopeHeaderBytes)
        {
            return Fail("Share code is truncated or incomplete.");
        }

        if (!envelope.AsSpan(0, 4).SequenceEqual(MagicBytes))
        {
            return Fail("Share code signature check failed.");
        }

        var envelopeVersion = envelope[4];
        if (envelopeVersion != CurrentFormatVersion)
        {
            return new PresetShareDecodeResult(
                false,
                null,
                null,
                null,
                null,
                null,
                $"Unsupported share envelope version (v{envelopeVersion}).",
                envelopeVersion);
        }

        var declaredLength = BinaryPrimitives.ReadInt32LittleEndian(envelope.AsSpan(6, 4));
        if (declaredLength <= 0 || declaredLength > MaxDecompressedJsonBytes)
        {
            return Fail("Share code declares an invalid or oversized payload.");
        }

        var expectedHash = envelope.AsSpan(10, 32);
        var compressedBytes = envelope.AsSpan(EnvelopeHeaderBytes);

        byte[] decompressed;
        try
        {
            decompressed = DecompressBoundedBrotli(compressedBytes, declaredLength);
        }
        catch
        {
            return Fail("Share code is corrupted and could not be decompressed.");
        }

        if (decompressed.Length != declaredLength)
        {
            return Fail("Share code integrity check failed (length mismatch).");
        }

        var actualHash = SHA256.HashData(decompressed);
        if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
        {
            return Fail("Share code integrity check failed (data appears modified or corrupted).");
        }

        SharedPresetPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<SharedPresetPayload>(decompressed, ShareJsonOptions);
        }
        catch
        {
            return Fail("Share code contains invalid preset JSON data.");
        }

        if (payload is null)
        {
            return Fail("Share code decoded to an empty preset.");
        }

        if (payload.PayloadVersion != CurrentFormatVersion)
        {
            return new PresetShareDecodeResult(
                false,
                null,
                null,
                null,
                null,
                null,
                $"Unsupported preset payload version (v{payload.PayloadVersion}).",
                payload.PayloadVersion);
        }

        if (!string.Equals(payload.App, "OnceMKBMacro", StringComparison.OrdinalIgnoreCase))
        {
            return Fail("Share code belongs to an unrecognized application format.");
        }

        if (string.IsNullOrWhiteSpace(payload.ProfileName))
        {
            return Fail("Shared preset is missing a profile name.");
        }

        if ((payload.Macros?.Count ?? 0) > MaxMacros ||
            (payload.Favourites?.Count ?? 0) > MaxFavourites ||
            (payload.Macros?.Any(m => (m?.Events?.Count ?? 0) > MaxEventsPerMacro) ?? false))
        {
            return Fail("Shared preset exceeds safe macro or favourite limits.");
        }

        byte[]? embeddedIconBytes = null;
        if (!string.IsNullOrWhiteSpace(payload.EmbeddedIconPngBase64))
        {
            try
            {
                var decodedIcon = Convert.FromBase64String(payload.EmbeddedIconPngBase64);
                if (decodedIcon.Length <= MaxEmbeddedIconBytes && HasPngSignature(decodedIcon))
                {
                    embeddedIconBytes = decodedIcon;
                }
            }
            catch
            {
                // Non-fatal: ignore malformed embedded icon and import preset without icon.
                embeddedIconBytes = null;
            }
        }

        var rawConfig = new PresetConfiguration
        {
            Keyboard = payload.Keyboard ?? KeyboardPresetConfig.CreateDefault(),
            Mouse = payload.Mouse ?? MousePresetConfig.CreateDefault(),
            Macro = new MacroPresetConfig
            {
                Macros = payload.Macros ?? new List<MacroDefinition>(),
                LastSelectedMacroId = payload.Macros?.FirstOrDefault()?.Id,
                LastMacroPlaybackMode = payload.LastMacroPlaybackMode,
                LastMacroRepeatCount = payload.LastMacroRepeatCount,
                LastMacroPlaybackSpeed = MacroDefinition.ClampPlaybackSpeed(payload.LastMacroPlaybackSpeed),
                RecordMouseInMacros = payload.RecordMouseInMacros,
                ReplayMouseAtRecordedPosition = payload.ReplayMouseAtRecordedPosition,
                MouseRecordMode = payload.MouseRecordMode,
                MacroCoordinateMode = payload.MacroCoordinateMode
            },
            Favourites = payload.Favourites ?? new List<FavouriteItem>(),
            Focus = FocusPresetConfig.CreateDefault()
        };

        var sanitized = SettingsStoreService.SanitizePresetConfiguration(rawConfig);
        var reconstructedConfig = sanitized.Clone(regenerateIds: true);

        var profile = new GameProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = payload.ProfileName.Trim(),
            Icon = new ProfileIconInfo
            {
                SourceKind = embeddedIconBytes is not null
                    ? ProfileIconSourceKind.EmbeddedShare
                    : ProfileIconSourceKind.None
            },
            Configuration = reconstructedConfig,
            Notes = string.IsNullOrWhiteSpace(payload.Notes) ? null : payload.Notes.Trim(),
            SourceAttribution = "Imported from share code",
            CreatedUtc = DateTime.UtcNow,
            UpdatedUtc = DateTime.UtcNow,
            IsSessionOnly = true
        };

        return new PresetShareDecodeResult(
            true,
            payload,
            profile,
            embeddedIconBytes,
            string.IsNullOrWhiteSpace(payload.SuggestedPlatformName) ? null : payload.SuggestedPlatformName.Trim(),
            string.IsNullOrWhiteSpace(payload.SuggestedTitleRule) ? null : payload.SuggestedTitleRule.Trim(),
            null);
    }

    public string CreateShortPreview(string fullCode)
    {
        if (string.IsNullOrWhiteSpace(fullCode))
        {
            return string.Empty;
        }

        return fullCode.Length <= 34
            ? fullCode
            : $"{fullCode[..22]}… ({fullCode.Length} chars)";
    }

    private static string EncodeEnvelope(byte[] jsonBytes)
    {
        var hash = SHA256.HashData(jsonBytes);

        using var compressedMs = new MemoryStream();
        using (var brotli = new BrotliStream(compressedMs, CompressionLevel.Optimal, leaveOpen: true))
        {
            brotli.Write(jsonBytes, 0, jsonBytes.Length);
        }

        var compressedBytes = compressedMs.ToArray();
        var envelope = new byte[EnvelopeHeaderBytes + compressedBytes.Length];

        MagicBytes.CopyTo(envelope, 0);
        envelope[4] = CurrentFormatVersion;
        envelope[5] = 0; // reserved flags
        BinaryPrimitives.WriteInt32LittleEndian(envelope.AsSpan(6, 4), jsonBytes.Length);
        hash.CopyTo(envelope, 10);
        compressedBytes.CopyTo(envelope, EnvelopeHeaderBytes);

        return CodePrefix + ToBase64Url(envelope);
    }

    private static byte[] DecompressBoundedBrotli(ReadOnlySpan<byte> compressed, int expectedLength)
    {
        using var inputMs = new MemoryStream(compressed.ToArray());
        using var brotli = new BrotliStream(inputMs, CompressionMode.Decompress);
        using var outputMs = new MemoryStream(Math.Min(expectedLength, MaxDecompressedJsonBytes));

        var buffer = new byte[4096];
        var total = 0;
        while (true)
        {
            var read = brotli.Read(buffer, 0, buffer.Length);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > MaxDecompressedJsonBytes)
            {
                throw new InvalidDataException("Decompressed payload exceeds safety limit.");
            }

            outputMs.Write(buffer, 0, read);
        }

        return outputMs.ToArray();
    }

    private static string ToBase64Url(byte[] bytes)
        => Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var base64 = text.Replace('-', '+').Replace('_', '/');
        var mod = base64.Length % 4;
        if (mod == 2)
        {
            base64 += "==";
        }
        else if (mod == 3)
        {
            base64 += "=";
        }
        else if (mod == 1)
        {
            throw new FormatException("Invalid Base64 length.");
        }

        return Convert.FromBase64String(base64);
    }

    private static string StripWhitespace(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (!char.IsWhiteSpace(ch))
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static bool HasPngSignature(byte[] bytes)
        => bytes.Length >= PngSignature.Length &&
           bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature);

    private static PresetShareDecodeResult Fail(string message)
        => new(false, null, null, null, null, null, message);
}
