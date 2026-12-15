using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Firmware;

/// <summary>
/// Offline, streaming, read-only firmware package inspector.
/// Enforces archive size/entry bounds, ZIP Slip protection, XXE-safe XML parsing, and cancellation.
/// </summary>
public sealed class FirmwarePackageInspector : IFirmwarePackageInspector
{
    private const long DefaultMaxArchiveBytes = 16L * 1024 * 1024 * 1024; // 16 GB
    private const int DefaultMaxZipEntries = 10_000;
    private const int MaxMetadataEntryBytes = 512 * 1024; // 512 KB per text/XML metadata file

    private readonly IAppLogger _logger;
    private readonly long _maxArchiveBytes;
    private readonly int _maxZipEntries;

    public FirmwarePackageInspector(
        IAppLogger logger,
        long maxArchiveBytes = DefaultMaxArchiveBytes,
        int maxZipEntries = DefaultMaxZipEntries)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _maxArchiveBytes = maxArchiveBytes;
        _maxZipEntries = maxZipEntries;
    }

    public async Task<FirmwarePackageMetadata> InspectAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return InvalidResult(string.Empty, "Firmware file path is empty.");
        }

        var fileName = Path.GetFileName(filePath);
        if (!File.Exists(filePath))
        {
            return InvalidResult(filePath, $"Firmware file not found: '{fileName}'.");
        }

        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length == 0)
        {
            return InvalidResult(filePath, "Firmware file is empty (0 bytes).");
        }

        if (fileInfo.Length > _maxArchiveBytes)
        {
            return new FirmwarePackageMetadata
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeBytes = fileInfo.Length,
                IntegrityStatus = "Rejected",
                IsValidPackage = false,
                Issues =
                [
                    new FirmwareValidationIssue("ARCHIVE_TOO_LARGE", "Error",
                        $"File size ({fileInfo.Length} bytes) exceeds maximum allowed limit ({_maxArchiveBytes} bytes).")
                ]
            };
        }

        try
        {
            if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return await InspectZipAsync(filePath, fileName, fileInfo.Length, cancellationToken).ConfigureAwait(false);
            }

            if (fileName.EndsWith(".tar.md5", StringComparison.OrdinalIgnoreCase) ||
                fileName.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
            {
                return await InspectSamsungTarAsync(filePath, fileName, fileInfo.Length, cancellationToken).ConfigureAwait(false);
            }

            if (fileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                return await InspectQualcommXmlAsync(filePath, fileName, fileInfo.Length, cancellationToken).ConfigureAwait(false);
            }

            if (fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                return await InspectMediaTekScatterAsync(filePath, fileName, fileInfo.Length, cancellationToken).ConfigureAwait(false);
            }

            return new FirmwarePackageMetadata
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeBytes = fileInfo.Length,
                Format = FirmwarePackageFormat.Unknown,
                IntegrityStatus = "Unsupported",
                IsValidPackage = false,
                Issues =
                [
                    new FirmwareValidationIssue("UNSUPPORTED_FORMAT", "Warning",
                        $"Unsupported firmware extension '{Path.GetExtension(fileName)}'.")
                ]
            };
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Firmware", $"Firmware inspection cancelled for '{fileName}'.");
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError("Firmware", $"Failed to inspect firmware '{fileName}'.", ex);
            return InvalidResult(filePath, $"Inspection error: {ex.Message}", fileInfo.Length);
        }
    }

    private async Task<FirmwarePackageMetadata> InspectZipAsync(
        string filePath,
        string fileName,
        long fileSize,
        CancellationToken cancellationToken)
    {
        var issues = new List<FirmwareValidationIssue>();
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);

            if (archive.Entries.Count > _maxZipEntries)
            {
                return new FirmwarePackageMetadata
                {
                    FilePath = filePath,
                    FileName = fileName,
                    FileSizeBytes = fileSize,
                    IntegrityStatus = "Rejected",
                    IsValidPackage = false,
                    Issues =
                    [
                        new FirmwareValidationIssue("TOO_MANY_ENTRIES", "Error",
                            $"Archive contains {archive.Entries.Count} entries, exceeding maximum {_maxZipEntries}.")
                    ]
                };
            }

            ZipArchiveEntry? androidInfoEntry = null;
            ZipArchiveEntry? payloadPropsEntry = null;
            ZipArchiveEntry? otaMetadataEntry = null;
            var seenEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var detectedImages = new List<string>();
            var entryCount = archive.Entries.Count;

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (IsUnsafeArchivePath(entry.FullName))
                {
                    issues.Add(new FirmwareValidationIssue(
                        "ZIP_SLIP_DETECTED",
                        "Error",
                        $"Unsafe archive entry path detected: '{entry.FullName}'."));
                    return new FirmwarePackageMetadata
                    {
                        FilePath = filePath,
                        FileName = fileName,
                        FileSizeBytes = fileSize,
                        EntryCount = entryCount,
                        IntegrityStatus = "Rejected",
                        IsValidPackage = false,
                        Issues = issues
                    };
                }

                var normalized = entry.FullName.Replace('\\', '/');
                if (!seenEntries.Add(normalized))
                {
                    issues.Add(new FirmwareValidationIssue("DUPLICATE_ENTRY", "Warning",
                        $"Duplicate archive entry detected: '{normalized}'."));
                }

                if ((normalized.EndsWith(".img", StringComparison.OrdinalIgnoreCase) ||
                     normalized.EndsWith("payload.bin", StringComparison.OrdinalIgnoreCase)) &&
                    detectedImages.Count < 25)
                {
                    detectedImages.Add(Path.GetFileName(normalized));
                }

                if (normalized.EndsWith("android-info.txt", StringComparison.OrdinalIgnoreCase))
                {
                    androidInfoEntry ??= entry;
                }
                else if (normalized.EndsWith("payload_properties.txt", StringComparison.OrdinalIgnoreCase))
                {
                    payloadPropsEntry ??= entry;
                }
                else if (normalized.Equals("META-INF/com/android/metadata", StringComparison.OrdinalIgnoreCase))
                {
                    otaMetadataEntry ??= entry;
                }
            }

            if (androidInfoEntry is not null)
            {
                var content = await ReadBoundedTextAsync(androidInfoEntry, cancellationToken).ConfigureAwait(false);
                ParseKeyValueLines(content, props, issues, stripRequirePrefix: true);

                var board = FirstProp(props, "board");
                var product = FirstProp(props, "product", "device");
                var bootloader = FirstProp(props, "version-bootloader");
                var androidVer = FirstProp(props, "version-os", "android-version");
                var securityPatch = FirstProp(props, "security-patch", "version-security-patch");
                var region = FirstProp(props, "region", "csc");
                var fingerprint = FirstProp(props, "fingerprint", "build-fingerprint");

                if (detectedImages.Count == 0)
                {
                    issues.Add(new FirmwareValidationIssue("INCOMPLETE_PACKAGE", "Warning",
                        "Fastboot ZIP contains android-info.txt but no partition image (.img) payloads."));
                }

                var origins = BuildFieldOrigins(
                    manufacturer: PropertyOrigin.Unavailable,
                    model: product != "Unknown" ? PropertyOrigin.Inferred : PropertyOrigin.Unavailable,
                    codename: product != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    board: board != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    platform: PropertyOrigin.Unavailable,
                    androidVersion: androidVer != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    securityPatch: securityPatch != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    fingerprint: fingerprint != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    buildNumber: bootloader != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    region: region != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable);

                return new FirmwarePackageMetadata
                {
                    FilePath = filePath,
                    FileName = fileName,
                    FileSizeBytes = fileSize,
                    EntryCount = entryCount,
                    Format = FirmwarePackageFormat.AndroidFastbootZip,
                    Board = board,
                    Codename = product,
                    Model = product,
                    BuildVersion = bootloader,
                    BuildNumber = bootloader,
                    AndroidVersion = androidVer,
                    SecurityPatchLevel = securityPatch,
                    BuildFingerprint = fingerprint,
                    Region = region,
                    DetectedImages = detectedImages,
                    IntegrityStatus = "Verified (ZIP Structure)",
                    IsValidPackage = true,
                    Issues = issues,
                    FieldOrigins = origins,
                    RawProperties = props
                };
            }

            if (payloadPropsEntry is not null || otaMetadataEntry is not null)
            {
                if (payloadPropsEntry is not null)
                {
                    var content = await ReadBoundedTextAsync(payloadPropsEntry, cancellationToken).ConfigureAwait(false);
                    ParseKeyValueLines(content, props, issues, stripRequirePrefix: false);
                }

                if (otaMetadataEntry is not null)
                {
                    var content = await ReadBoundedTextAsync(otaMetadataEntry, cancellationToken).ConfigureAwait(false);
                    ParseKeyValueLines(content, props, issues, stripRequirePrefix: false);
                }

                var device = FirstProp(props, "pre-device", "device");
                var fingerprint = FirstProp(props, "post-build");
                var build = FirstProp(props, "post-build", "post-build-incremental");
                var securityPatch = FirstProp(props, "post-security-patch-level", "security-patch");
                var region = FirstProp(props, "ota-region", "region");

                var (fpBrand, fpVer, fpBuildNum) = ParseFingerprintParts(fingerprint);
                var androidVer = FirstProp(props, "post-sdk-level");
                if (androidVer == "Unknown" && fpVer != "Unknown")
                {
                    androidVer = fpVer;
                }

                var integrity = props.ContainsKey("FILE_HASH") ? "Verified (OTA Payload Metadata)" : "Verified (ZIP Structure)";
                var origins = BuildFieldOrigins(
                    manufacturer: fpBrand != "Unknown" ? PropertyOrigin.Inferred : PropertyOrigin.Unavailable,
                    model: device != "Unknown" ? PropertyOrigin.Inferred : PropertyOrigin.Unavailable,
                    codename: device != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    board: PropertyOrigin.Unavailable,
                    platform: PropertyOrigin.Unavailable,
                    androidVersion: androidVer != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    securityPatch: securityPatch != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    fingerprint: fingerprint != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable,
                    buildNumber: fpBuildNum != "Unknown" ? PropertyOrigin.Inferred : PropertyOrigin.Unavailable,
                    region: region != "Unknown" ? PropertyOrigin.Detected : PropertyOrigin.Unavailable);

                return new FirmwarePackageMetadata
                {
                    FilePath = filePath,
                    FileName = fileName,
                    FileSizeBytes = fileSize,
                    EntryCount = entryCount,
                    Format = FirmwarePackageFormat.AndroidOtaZip,
                    Manufacturer = fpBrand,
                    Codename = device,
                    Model = device,
                    BuildVersion = build,
                    BuildNumber = fpBuildNum != "Unknown" ? fpBuildNum : build,
                    AndroidVersion = androidVer,
                    SecurityPatchLevel = securityPatch,
                    BuildFingerprint = fingerprint,
                    Region = region,
                    DetectedImages = detectedImages,
                    IntegrityStatus = integrity,
                    IsValidPackage = true,
                    Issues = issues,
                    FieldOrigins = origins,
                    RawProperties = props
                };
            }

            issues.Add(new FirmwareValidationIssue("MISSING_METADATA", "Warning",
                "ZIP archive does not contain android-info.txt, payload_properties.txt, or OTA metadata."));

            return new FirmwarePackageMetadata
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeBytes = fileSize,
                Format = FirmwarePackageFormat.Unknown,
                IntegrityStatus = "Unverified",
                IsValidPackage = false,
                Issues = issues
            };
        }
        catch (InvalidDataException ex)
        {
            return InvalidResult(filePath, $"Corrupted or invalid ZIP archive: {ex.Message}", fileSize);
        }
    }

    private async Task<FirmwarePackageMetadata> InspectSamsungTarAsync(
        string filePath,
        string fileName,
        long fileSize,
        CancellationToken cancellationToken)
    {
        var issues = new List<FirmwareValidationIssue>();
        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (fileSize < 512)
        {
            return InvalidResult(filePath, "File is too small to be a valid TAR/TAR.MD5 archive.", fileSize);
        }

        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        var header = new byte[512];
        var read = await stream.ReadAsync(header.AsMemory(0, 512), cancellationToken).ConfigureAwait(false);
        if (read < 512)
        {
            return InvalidResult(filePath, "Unable to read TAR header.", fileSize);
        }

        var firstEntryName = Encoding.ASCII.GetString(header, 0, 100).TrimEnd('\0', ' ');
        var magic = Encoding.ASCII.GetString(header, 257, 5);
        if (!string.Equals(magic, "ustar", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(firstEntryName))
        {
            return InvalidResult(filePath, "Invalid TAR header signature.", fileSize);
        }

        if (!string.IsNullOrWhiteSpace(firstEntryName))
        {
            props["first_tar_entry"] = firstEntryName;
        }

        var integrity = "Verified (TAR Header)";
        if (fileName.EndsWith(".tar.md5", StringComparison.OrdinalIgnoreCase))
        {
            var md5LineInfo = await TryVerifyTrailingMd5Async(filePath, fileSize, cancellationToken).ConfigureAwait(false);
            integrity = md5LineInfo.Status;
            if (md5LineInfo.Issue is not null)
            {
                issues.Add(md5LineInfo.Issue);
            }
            if (!string.IsNullOrWhiteSpace(md5LineInfo.ExpectedMd5))
            {
                props["expected_md5"] = md5LineInfo.ExpectedMd5;
            }
        }

        var modelGuess = ExtractSamsungModelFromName(fileName);

        return new FirmwarePackageMetadata
        {
            FilePath = filePath,
            FileName = fileName,
            FileSizeBytes = fileSize,
            Format = FirmwarePackageFormat.SamsungTarMd5,
            Manufacturer = "Samsung",
            Model = modelGuess,
            IntegrityStatus = integrity,
            IsValidPackage = issues.All(i => i.Severity != "Error"),
            Issues = issues,
            RawProperties = props
        };
    }

    private async Task<FirmwarePackageMetadata> InspectQualcommXmlAsync(
        string filePath,
        string fileName,
        long fileSize,
        CancellationToken cancellationToken)
    {
        if (fileSize > MaxMetadataEntryBytes * 4)
        {
            return InvalidResult(filePath, "XML file exceeds maximum safe metadata inspection size.", fileSize);
        }

        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var issues = new List<FirmwareValidationIssue>();
        var programCount = 0;
        var patchCount = 0;

        try
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 16384, useAsync: true);
            var settings = new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };

            using var reader = XmlReader.Create(stream, settings);
            while (await reader.ReadAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.Name.Equals("program", StringComparison.OrdinalIgnoreCase))
                {
                    programCount++;
                    var sector = reader.GetAttribute("SECTOR_SIZE_IN_BYTES");
                    if (!string.IsNullOrWhiteSpace(sector))
                    {
                        props["sector_size"] = sector;
                    }
                }
                else if (reader.Name.Equals("patch", StringComparison.OrdinalIgnoreCase))
                {
                    patchCount++;
                }
            }

            if (programCount == 0 && patchCount == 0)
            {
                issues.Add(new FirmwareValidationIssue("NOT_QUALCOMM_XML", "Warning",
                    "XML does not contain Qualcomm <program> or <patch> elements."));
                return new FirmwarePackageMetadata
                {
                    FilePath = filePath,
                    FileName = fileName,
                    FileSizeBytes = fileSize,
                    Format = FirmwarePackageFormat.Unknown,
                    IntegrityStatus = "Unsupported",
                    IsValidPackage = false,
                    Issues = issues
                };
            }

            props["program_entries"] = programCount.ToString();
            props["patch_entries"] = patchCount.ToString();

            return new FirmwarePackageMetadata
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeBytes = fileSize,
                Format = FirmwarePackageFormat.QualcommXml,
                Platform = "Qualcomm",
                IntegrityStatus = "Verified (XML Structure)",
                IsValidPackage = true,
                Issues = issues,
                RawProperties = props
            };
        }
        catch (XmlException ex)
        {
            return InvalidResult(filePath, $"Malformed XML: {ex.Message}", fileSize);
        }
    }

    private async Task<FirmwarePackageMetadata> InspectMediaTekScatterAsync(
        string filePath,
        string fileName,
        long fileSize,
        CancellationToken cancellationToken)
    {
        if (fileSize > MaxMetadataEntryBytes * 2)
        {
            return InvalidResult(filePath, "Scatter text file exceeds maximum safe metadata inspection size.", fileSize);
        }

        var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var issues = new List<FirmwareValidationIssue>();

        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 16384, useAsync: true);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        string? line;
        while ((line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false)) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("platform:", StringComparison.OrdinalIgnoreCase))
            {
                props["platform"] = trimmed["platform:".Length..].Trim();
            }
            else if (trimmed.StartsWith("project:", StringComparison.OrdinalIgnoreCase))
            {
                props["project"] = trimmed["project:".Length..].Trim();
            }
            else if (trimmed.StartsWith("storage:", StringComparison.OrdinalIgnoreCase))
            {
                props["storage"] = trimmed["storage:".Length..].Trim();
            }
        }

        if (!props.ContainsKey("platform") && !fileName.Contains("scatter", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new FirmwareValidationIssue("NOT_MTK_SCATTER", "Warning",
                "Text file does not contain MediaTek scatter platform headers."));
            return new FirmwarePackageMetadata
            {
                FilePath = filePath,
                FileName = fileName,
                FileSizeBytes = fileSize,
                Format = FirmwarePackageFormat.Unknown,
                IntegrityStatus = "Unsupported",
                IsValidPackage = false,
                Issues = issues
            };
        }

        var board = FirstProp(props, "platform", "project");
        return new FirmwarePackageMetadata
        {
            FilePath = filePath,
            FileName = fileName,
            FileSizeBytes = fileSize,
            Format = FirmwarePackageFormat.MediaTekScatter,
            Platform = "MediaTek",
            Board = board,
            Codename = FirstProp(props, "project"),
            IntegrityStatus = "Verified (Scatter Metadata)",
            IsValidPackage = true,
            Issues = issues,
            RawProperties = props
        };
    }

    private static async Task<(string Status, string? ExpectedMd5, FirmwareValidationIssue? Issue)> TryVerifyTrailingMd5Async(
        string filePath,
        long fileSize,
        CancellationToken cancellationToken)
    {
        var tailSize = (int)Math.Min(512, fileSize);
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        stream.Seek(-tailSize, SeekOrigin.End);
        var tailBuffer = new byte[tailSize];
        var read = await stream.ReadAsync(tailBuffer.AsMemory(0, tailSize), cancellationToken).ConfigureAwait(false);
        var tailText = Encoding.ASCII.GetString(tailBuffer, 0, read);

        // Odin .tar.md5 appends "<32-hex-md5>  <filename>\n" after NUL-padded tar blocks.
        var lines = tailText.Split(['\n', '\r', '\0'], StringSplitOptions.RemoveEmptyEntries);
        var lastLine = lines.LastOrDefault()?.Trim() ?? string.Empty;
        var parts = lastLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 1 || parts[0].Length != 32 || !parts[0].All(Uri.IsHexDigit))
        {
            return ("Unverified (No MD5 Footer)", null,
                new FirmwareValidationIssue("NO_MD5_FOOTER", "Warning", "No valid trailing MD5 checksum line found in .tar.md5."));
        }

        var expectedMd5 = parts[0].ToLowerInvariant();
        var trailingNewlineBytes = tailText.EndsWith("\r\n", StringComparison.Ordinal) ? 2
            : tailText.EndsWith('\n') ? 1 : 0;
        var footerByteLength = Encoding.ASCII.GetByteCount(lastLine) + trailingNewlineBytes;
        var payloadLength = fileSize - footerByteLength;
        if (payloadLength <= 0)
        {
            return ("Failed", expectedMd5, new FirmwareValidationIssue("INVALID_MD5_FOOTER", "Error", "Invalid MD5 footer offset."));
        }

        stream.Seek(0, SeekOrigin.Begin);
        using var md5 = MD5.Create();
        var buffer = new byte[65536];
        long remaining = payloadLength;
        while (remaining > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var toRead = (int)Math.Min(buffer.Length, remaining);
            var chunk = await stream.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
            if (chunk <= 0) break;
            md5.TransformBlock(buffer, 0, chunk, null, 0);
            remaining -= chunk;
        }
        md5.TransformFinalBlock([], 0, 0);

        var actualMd5 = Convert.ToHexString(md5.Hash ?? []).ToLowerInvariant();
        if (!string.Equals(actualMd5, expectedMd5, StringComparison.OrdinalIgnoreCase))
        {
            return ("MD5 Mismatch", expectedMd5,
                new FirmwareValidationIssue("MD5_MISMATCH", "Error",
                    $"MD5 integrity check failed (expected {expectedMd5}, actual {actualMd5})."));
        }

        return ("Verified (MD5 Match)", expectedMd5, null);
    }

    private static async Task<string> ReadBoundedTextAsync(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var entryStream = entry.Open();
        using var reader = new StreamReader(entryStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var buffer = new char[Math.Min(MaxMetadataEntryBytes, 65536)];
        var sb = new StringBuilder();
        int totalRead = 0;

        while (totalRead < MaxMetadataEntryBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var toRead = Math.Min(buffer.Length, MaxMetadataEntryBytes - totalRead);
            var read = await reader.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            sb.Append(buffer, 0, read);
            totalRead += read;
        }

        return sb.ToString();
    }

    private static void ParseKeyValueLines(
        string content,
        Dictionary<string, string> props,
        List<FirmwareValidationIssue> issues,
        bool stripRequirePrefix)
    {
        foreach (var rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.StartsWith('#')) continue;

            if (stripRequirePrefix && line.StartsWith("require ", StringComparison.OrdinalIgnoreCase))
            {
                line = line["require ".Length..].Trim();
            }

            var eqIndex = line.IndexOf('=');
            if (eqIndex <= 0) continue;

            var key = line[..eqIndex].Trim();
            var value = line[(eqIndex + 1)..].Trim();
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value))
            {
                if (props.TryGetValue(key, out var existing) &&
                    !string.Equals(existing, value, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new FirmwareValidationIssue("CONFLICTING_METADATA", "Warning",
                        $"Conflicting metadata for '{key}': '{existing}' vs '{value}'."));
                }

                props[key] = value;
            }
        }
    }

    private static (string Brand, string AndroidVersion, string BuildNumber) ParseFingerprintParts(string fingerprint)
    {
        // Standard Android fingerprint: brand/product/device:version/buildId/incremental:type/tags
        if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint == "Unknown")
        {
            return ("Unknown", "Unknown", "Unknown");
        }

        var colonParts = fingerprint.Split(':');
        var brand = colonParts[0].Split('/').FirstOrDefault() ?? "Unknown";
        if (string.IsNullOrWhiteSpace(brand)) brand = "Unknown";

        var androidVer = "Unknown";
        var buildNum = "Unknown";
        if (colonParts.Length >= 2)
        {
            var midParts = colonParts[1].Split('/');
            if (midParts.Length >= 1 && !string.IsNullOrWhiteSpace(midParts[0]))
            {
                androidVer = midParts[0];
            }
            if (midParts.Length >= 2 && !string.IsNullOrWhiteSpace(midParts[1]))
            {
                buildNum = midParts[1];
            }
        }

        return (brand, androidVer, buildNum);
    }

    private static IReadOnlyDictionary<string, PropertyOrigin> BuildFieldOrigins(
        PropertyOrigin manufacturer,
        PropertyOrigin model,
        PropertyOrigin codename,
        PropertyOrigin board,
        PropertyOrigin platform,
        PropertyOrigin androidVersion,
        PropertyOrigin securityPatch,
        PropertyOrigin fingerprint,
        PropertyOrigin buildNumber,
        PropertyOrigin region) =>
        new Dictionary<string, PropertyOrigin>(StringComparer.OrdinalIgnoreCase)
        {
            ["Manufacturer"] = manufacturer,
            ["Model"] = model,
            ["Codename"] = codename,
            ["Board"] = board,
            ["Platform"] = platform,
            ["AndroidVersion"] = androidVersion,
            ["SecurityPatchLevel"] = securityPatch,
            ["BuildFingerprint"] = fingerprint,
            ["BuildNumber"] = buildNumber,
            ["Region"] = region
        };

    private static bool IsUnsafeArchivePath(string entryPath)
    {
        if (string.IsNullOrWhiteSpace(entryPath)) return true;
        if (entryPath.StartsWith('/') || entryPath.StartsWith('\\') || entryPath.Contains(':')) return true;

        var segments = entryPath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s => s == "..");
    }

    private static string ExtractSamsungModelFromName(string fileName)
    {
        // Match common Samsung model tokens such as SM-G991B, SM-S918B, etc.
        var parts = fileName.Split(['_', '.', ' '], StringSplitOptions.RemoveEmptyEntries);
        var match = parts.FirstOrDefault(p => p.StartsWith("SM-", StringComparison.OrdinalIgnoreCase));
        return match is not null ? match.ToUpperInvariant() : "Unknown";
    }

    private static string FirstProp(Dictionary<string, string> props, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (props.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val))
            {
                return val;
            }
        }

        return "Unknown";
    }

    private static FirmwarePackageMetadata InvalidResult(string filePath, string message, long size = 0) =>
        new()
        {
            FilePath = filePath,
            FileName = string.IsNullOrWhiteSpace(filePath) ? "Unknown" : Path.GetFileName(filePath),
            FileSizeBytes = size,
            IntegrityStatus = "Failed",
            IsValidPackage = false,
            Issues = [new FirmwareValidationIssue("INSPECTION_FAILED", "Error", message)]
        };
}
