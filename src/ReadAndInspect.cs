// Read-only queries, SDK diagnostics, RIS export, duplicate comparison, identifier lookup,
// and attachment listing/export (with LinkedResource.CacheAsync support).
// Portions of SDK reflection and Citavi object-model access adapted from ClaudeCitavi v0.4.1
// (MIT License, Copyright (c) 2026 Dennis Hertell; see NOTICE.md).
// Composed into the macro by the initializers; never mutates Citavi project entities.
using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Text;
using System.Collections.Generic;
using SwissAcademic.Citavi;
using SwissAcademic.Citavi.Shell;

public static class CitaviReadAndInspect {
    public const string ModuleVersion = "10.1-rc15";
    public const long MaxAttachmentBytes = 200L * 1024L * 1024L;
    static readonly System.Reflection.BindingFlags AnyPublic =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
    static readonly System.Reflection.BindingFlags InstPublic =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
    static readonly string[] InspectSkipProperties = {
        "Project", "Engine", "DesktopProjectConfiguration", "CloudProjectInfo",
        "ConnectionString", "Password", "Token", "AccessToken", "RefreshToken",
        "Credentials", "Parent", "Owner", "Shell", "Addresses", "CacheFilePath",
        "LocalPath", "AttachmentsFolderPath", "FullPath"
    };
    static readonly string[] AllowedPdfNetTypes = {
        "pdftron.PDF.PDFDoc",
        "pdftron.PDF.TextExtractor",
        "pdftron.PDF.TextSearch",
        "pdftron.PDF.Highlights"
    };
    static bool cloudCacheTimeoutPending;
    public static bool IsCloudCachePending { get { return cloudCacheTimeoutPending; } }
    internal static void ResetCloudCachePendingForTest() { cloudCacheTimeoutPending = false; }

    public static string GetCitaviProductVersion() {
        try {
            string loc = typeof(Project).Assembly.Location;
            if (!String.IsNullOrEmpty(loc) && File.Exists(loc)) {
                var fvi = System.Diagnostics.FileVersionInfo.GetVersionInfo(loc);
                if (fvi != null && !String.IsNullOrWhiteSpace(fvi.ProductVersion)) return fvi.ProductVersion.Trim();
                if (fvi != null && !String.IsNullOrWhiteSpace(fvi.FileVersion)) return fvi.FileVersion.Trim();
            }
        } catch { }
        try {
            var v = typeof(Project).Assembly.GetName().Version;
            if (v != null) return v.ToString();
        } catch { }
        return "";
    }

    internal static object GetProp(object target, string name) {
        if (target == null || String.IsNullOrEmpty(name)) return null;
        var p = target.GetType().GetProperty(name, InstPublic);
        if (p == null || p.GetIndexParameters().Length != 0) return null;
        try { return p.GetValue(target, null); } catch { return null; }
    }

    internal static bool SetProp(object target, string name, object value) {
        if (target == null || String.IsNullOrEmpty(name)) return false;
        var p = target.GetType().GetProperty(name, InstPublic);
        if (p == null || !p.CanWrite || p.GetIndexParameters().Length != 0) return false;
        p.SetValue(target, value, null);
        return true;
    }

    internal static void RequireSetProp(object target, string name, object value, string label) {
        if (!SetProp(target, name, value))
            throw new InvalidOperationException("SDK-Eigenschaft fehlt oder ist schreibgeschuetzt: " + label + "." + name);
    }

    internal static string GetStr(object target, string name) {
        object v = GetProp(target, name);
        if (v == null) return "";
        if (v is string) return (string)v;
        object orig = GetProp(v, "OriginalString");
        if (orig is string) return (string)orig;
        return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }

    internal static string GetGuidStr(object target) {
        if (target == null) return "";
        object v = GetProp(target, "Id");
        return v == null ? "" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
    }

    // P2-6: Never pass user-supplied strings to Assembly.GetType (which can trigger assembly resolution).
    // Strictly match against types already enumerated from already-loaded Citavi/SwissAcademic/PDFNet assemblies.
    internal static Type FindLoadedType(string name) {
        if (String.IsNullOrWhiteSpace(name)) return null;
        string needle = name.Trim();
        if (needle.IndexOf(',') >= 0 || needle.IndexOf('[') >= 0) return null;
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        Type shortMatch = null;
        foreach (var asm in assemblies) {
            string an = asm.GetName().Name ?? "";
            if (!an.StartsWith("SwissAcademic", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(an, "Citavi", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(an, "PDFNet", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var t in SafeGetTypes(asm)) {
                if (String.Equals(t.FullName, needle, StringComparison.OrdinalIgnoreCase)) return t;
                if (shortMatch == null && String.Equals(t.Name, needle, StringComparison.OrdinalIgnoreCase)) shortMatch = t;
            }
        }
        return shortMatch;
    }

    // Strict hardcoded allowlist of 4 PDFNet types only; never accepts user-supplied names.
    internal static Type FindPdfNetType(string fullName) {
        if (!AllowedPdfNetTypes.Contains(fullName))
            throw new InvalidOperationException("Nicht freigegebener PDFNet-Typ: " + fullName);
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) {
            if (String.Equals(asm.GetName().Name, "PDFNet", StringComparison.OrdinalIgnoreCase)) {
                var t = asm.GetType(fullName, false, false);
                if (t != null) return t;
            }
        }
        return Type.GetType(fullName + ", PDFNet", false, false);
    }

    static Type[] SafeGetTypes(System.Reflection.Assembly asm) {
        try { return asm.GetTypes(); }
        catch (System.Reflection.ReflectionTypeLoadException ex) {
            return ex.Types.Where(t => t != null).ToArray();
        } catch { return new Type[0]; }
    }

    internal static string SafeAttr(string value) {
        if (String.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++) {
            char ch = value[i];
            if (XmlConvert.IsXmlChar(ch) && ch != '\uFFFD') sb.Append(ch);
        }
        return sb.ToString();
    }

    internal static void AppendScalarChild(XmlElement parent, string tag, string value) {
        var el = parent.OwnerDocument.CreateElement(tag);
        CitaviMacro.WriteScalar(el, value ?? "");
        parent.AppendChild(el);
    }

    internal static Reference FindRef(Project project, string id) {
        Guid g;
        if (!Guid.TryParseExact(id ?? "", "D", out g)) throw new InvalidOperationException("Titel-ID ungueltig: " + id);
        var r = project.References.FirstOrDefault(x => x.Id == g);
        if (r == null) throw new InvalidOperationException("Titel-ID nicht im gebundenen Projekt: " + id);
        return r;
    }

    internal static Category FindCategory(Project project, string id) {
        Guid g;
        if (!Guid.TryParseExact(id ?? "", "D", out g)) throw new InvalidOperationException("Kategorie-ID ungueltig: " + id);
        var c = project.AllCategories.FirstOrDefault(x => x.Id == g);
        if (c == null) throw new InvalidOperationException("Kategorie-ID nicht im gebundenen Projekt: " + id);
        return c;
    }

    internal static KnowledgeItem FindKnowledgeItem(Project project, string id) {
        Guid g;
        if (!Guid.TryParseExact(id ?? "", "D", out g)) throw new InvalidOperationException("Wissenselement-ID ungueltig: " + id);
        foreach (var r in project.References) {
            var q = r.Quotations.FirstOrDefault(x => x.Id == g);
            if (q != null) return q;
        }
        var th = project.Thoughts.FirstOrDefault(x => x.Id == g);
        if (th != null) return th;
        throw new InvalidOperationException("Wissenselement-ID nicht im gebundenen Projekt: " + id);
    }

    internal static Location FindLocation(Reference reference, string locationId) {
        Guid g;
        if (!Guid.TryParseExact(locationId ?? "", "D", out g)) throw new InvalidOperationException("Anhangs-ID ungueltig: " + locationId);
        var loc = reference.Locations.FirstOrDefault(x => x.Id == g);
        if (loc == null) throw new InvalidOperationException("Anhangs-ID gehoert nicht zum angegebenen Titel: " + locationId);
        return loc;
    }

    // Fixes ClaudeCitavi Attachments.cs:82 bug where RemoteUri was misclassified as "cloud".
    internal static string ClassifyStorage(string linkedResourceType) {
        string rt = linkedResourceType ?? "";
        if (String.Equals(rt, "AttachmentRemote", StringComparison.OrdinalIgnoreCase)) return "cloud";
        if (String.Equals(rt, "AttachmentFile", StringComparison.OrdinalIgnoreCase)) return "local";
        if (String.Equals(rt, "RemoteUri", StringComparison.OrdinalIgnoreCase)) return "url";
        if (String.Equals(rt, "AbsoluteFileUri", StringComparison.OrdinalIgnoreCase) ||
            String.Equals(rt, "RelativeFileUri", StringComparison.OrdinalIgnoreCase)) return "linked";
        return "other";
    }

    internal static Func<string, FileAttributes> GetAttributesOverride = null;
    internal static Func<string, DriveType> GetDriveTypeOverride = null;

    // P1-4 (10.1-rc5): Pure string/drive/allowed-root validation with ZERO disk metadata probes.
    internal static string ValidateSafeLocalPathSyntaxAndDrive(string rawPath, string[] allowedRoots, bool requireAllowedRoot) {
        if (String.IsNullOrWhiteSpace(rawPath)) return "";
        string p = rawPath.Trim();
        if (p.StartsWith("\\\\", StringComparison.Ordinal) ||
            p.StartsWith("//", StringComparison.Ordinal) ||
            p.StartsWith("\\??\\", StringComparison.Ordinal) ||
            p.StartsWith("\\\\?\\", StringComparison.Ordinal) ||
            p.StartsWith("\\\\.\\", StringComparison.Ordinal))
            throw new InvalidOperationException("UNC-, Geraete- oder Netzwerkpfad ist fuer Anhaenge gesperrt.");
        if (p.Length < 3 || !Char.IsLetter(p[0]) || p[1] != ':' || (p[2] != '\\' && p[2] != '/'))
            throw new InvalidOperationException("Nur expliziter lokaler Laufwerkspfad ohne UNC/ADS erlaubt.");
        if (p.Substring(2).IndexOf(':') >= 0)
            throw new InvalidOperationException("Alternate Data Stream (ADS) im Dateipfad nicht erlaubt.");
        string full = Path.GetFullPath(p);
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || full.Length < 3 || full.Substring(2).IndexOf(':') >= 0)
            throw new InvalidOperationException("Kanonisierter Pfad ist kein gueltiger lokaler Dateipfad.");
        string root = Path.GetPathRoot(full);
        // P1-9: Reject mapped network drives BEFORE any filesystem access!
        DriveType dt;
        try {
            dt = GetDriveTypeOverride != null ? GetDriveTypeOverride(root) : new DriveInfo(root).DriveType;
        } catch {
            throw new InvalidOperationException("Laufwerkstyp fuer Anhangspfad konnte nicht sicher geprueft werden.");
        }
        if (dt == DriveType.Network || dt == DriveType.Unknown || dt == DriveType.NoRootDirectory)
            throw new InvalidOperationException("Netzlaufwerk oder unbekannter Laufwerkstyp ist fuer Anhaenge gesperrt (" + dt + ").");
        // P1-9: Enforce allowed Citavi roots BEFORE any filesystem probe!
        if (requireAllowedRoot) {
            bool inRoot = false;
            if (allowedRoots != null) {
                foreach (string ar in allowedRoots) {
                    if (String.IsNullOrWhiteSpace(ar)) continue;
                    string normRoot;
                    try { normRoot = Path.GetFullPath(ar).TrimEnd('\\', '/') + "\\"; } catch { continue; }
                    if (full.StartsWith(normRoot, StringComparison.OrdinalIgnoreCase)) { inRoot = true; break; }
                }
            }
            if (!inRoot)
                throw new InvalidOperationException("Anhangspfad liegt ausserhalb der zugelassenen Citavi-Anhangs-/Cache-Ordner.");
        }
        return full;
    }

    // P1-7 & P1-9: Validate drive type, allowed roots, and top-down ReparsePoints BEFORE touching leaf paths
    // to prevent UNC/mapped-SMB NTLM leaks, junction traversal, arbitrary local file disclosure, and oversized reads.
    internal static string ValidateSafeLocalPath(string rawPath, string[] allowedRoots, bool requireAllowedRoot, long maxBytes = MaxAttachmentBytes) {
        string full = ValidateSafeLocalPathSyntaxAndDrive(rawPath, allowedRoots, requireAllowedRoot);
        if (String.IsNullOrEmpty(full)) return "";
        string root = Path.GetPathRoot(full);
        // P1-9: Walk TOP-DOWN from drive root to leaf so a redirected ancestor is rejected before touching any child!
        string rel = full.Substring(root.Length);
        string[] segments = rel.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        string cur = root.TrimEnd('\\');
        for (int i = 0; i < segments.Length; i++) {
            cur = cur + "\\" + segments[i];
            if (GetAttributesOverride != null) {
                FileAttributes ovAttr;
                bool hasOv = false;
                try { ovAttr = GetAttributesOverride(cur); hasOv = true; } catch { ovAttr = 0; }
                if (hasOv && (ovAttr & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Symlink oder Junction im Anhangspfad nicht erlaubt.");
            } else if (Directory.Exists(cur) || File.Exists(cur)) {
                var attrs = File.GetAttributes(cur);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Symlink oder Junction im Anhangspfad nicht erlaubt.");
            } else {
                // Stop walking once a prefix does not exist yet
                break;
            }
        }
        if (File.Exists(full)) {
            long len = new FileInfo(full).Length;
            if (len > maxBytes)
                throw new InvalidOperationException("Anhangsdatei ueberschreitet die Obergrenze von " + (maxBytes / (1024L * 1024L)) + " MiB.");
        }
        return full;
    }

    // P1-4 & P2-2 (10.1-rc5): Zero-TOCTOU file opening for attachment export/read using mscorlib Win32Native.SafeCreateFile
    // via mscorlib reflection (no P/Invoke attributes or dynamic assembly loading). Performs ZERO disk metadata probes
    // before pinning EVERY ancestor directory top-down with FILE_LIST_DIRECTORY (without FileShare.Delete) so the Windows
    // kernel blocks any concurrent rename/move/junction swap, rejects any unpinnable ancestor fail-closed, opens the leaf
    // file with FILE_FLAG_OPEN_REPARSE_POINT, verifies FILE_TYPE_DISK and non-ReparsePoint on all pinned components, and
    // guarantees FileStream/handle disposal on every error path.
    internal sealed class PinnedSafeFileStream : IDisposable {
        public readonly FileStream Stream;
        public readonly string FullPath;
        readonly List<IDisposable> pinnedHandles;
        public PinnedSafeFileStream(FileStream stream, string fullPath, List<IDisposable> handles) {
            Stream = stream;
            FullPath = fullPath;
            pinnedHandles = handles;
        }
        public void Dispose() {
            try { if (Stream != null) Stream.Dispose(); } catch { }
            if (pinnedHandles != null) {
                for (int i = pinnedHandles.Count - 1; i >= 0; i--) {
                    try { if (pinnedHandles[i] != null) pinnedHandles[i].Dispose(); } catch { }
                }
            }
        }
    }

    static readonly Type Win32NativeType = typeof(object).Assembly.GetType("Microsoft.Win32.Win32Native", false);
    static readonly System.Reflection.MethodInfo SafeCreateFileMethod = Win32NativeType == null ? null : Win32NativeType.GetMethod("SafeCreateFile", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
    static readonly System.Reflection.MethodInfo GetFileTypeMethod = Win32NativeType == null ? null : Win32NativeType.GetMethod("GetFileType", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

    internal static PinnedSafeFileStream OpenSafeLocalFileRead(string rawPath, string[] allowedRoots, bool requireAllowedRoot, long maxBytes = MaxAttachmentBytes) {
        // P1-4: Pure syntax + DriveType + allowedRoots validation ONLY (zero disk probes before pinning!).
        string full = ValidateSafeLocalPathSyntaxAndDrive(rawPath, allowedRoots, requireAllowedRoot);
        if (String.IsNullOrEmpty(full)) throw new FileNotFoundException("Anhangsdatei nicht angegeben.");
        if (SafeCreateFileMethod == null || GetFileTypeMethod == null)
            throw new InvalidOperationException("Win32Native SafeCreateFile/GetFileType nicht verfuegbar; sicherer Dateizugriff abgebrochen.");
        string root = Path.GetPathRoot(full);
        var pinned = new List<IDisposable>();
        Microsoft.Win32.SafeHandles.SafeFileHandle leafHandle = null;
        FileStream fs = null;
        try {
            string rel = full.Substring(root.Length);
            string[] segments = rel.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 1) throw new InvalidOperationException("Ungueltiger Dateipfad fuer Anhang.");
            string cur = root.TrimEnd('\\');
            // Pin EVERY ancestor directory TOP-DOWN with FILE_LIST_DIRECTORY (0x1), FileShare.ReadWrite (NO Delete!),
            // FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT (0x02200000). NEVER skip an unpinnable ancestor!
            for (int i = 0; i < segments.Length - 1; i++) {
                cur = cur + "\\" + segments[i];
                var dirHandle = (Microsoft.Win32.SafeHandles.SafeFileHandle)SafeCreateFileMethod.Invoke(null, new object[] {
                    cur, 0x00000001, FileShare.ReadWrite, null, FileMode.Open, 0x02000000 | 0x00200000, IntPtr.Zero
                });
                if (dirHandle == null || dirHandle.IsInvalid) {
                    int w32 = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    if (dirHandle != null) dirHandle.Dispose();
                    if (w32 == 2 || w32 == 3)
                        throw new DirectoryNotFoundException("Uebergeordnetes Verzeichnis existiert nicht (Win32=" + w32 + "): " + Path.GetFileName(cur));
                    if (w32 == 5)
                        throw new UnauthorizedAccessException("Zugriff auf uebergeordnetes Verzeichnis verweigert (Win32=5): " + Path.GetFileName(cur));
                    throw new IOException("Uebergeordnetes Verzeichnis konnte nicht sicher gepinnt werden (Win32=" + w32 + "): " + Path.GetFileName(cur));
                }
                pinned.Add(dirHandle);
                var dAttr = GetAttributesOverride != null ? GetAttributesOverride(cur) : File.GetAttributes(cur);
                if ((dAttr & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Symlink oder Junction im Anhangspfad nicht erlaubt.");
            }
            // Open leaf file with GENERIC_READ, FileShare.Read (NO Write/Delete!), FILE_FLAG_OPEN_REPARSE_POINT (0x00200000)
            leafHandle = (Microsoft.Win32.SafeHandles.SafeFileHandle)SafeCreateFileMethod.Invoke(null, new object[] {
                full, unchecked((int)0x80000000u), FileShare.Read, null, FileMode.Open, 0x00200000, IntPtr.Zero
            });
            if (leafHandle == null || leafHandle.IsInvalid) {
                int w32 = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                if (leafHandle != null) { leafHandle.Dispose(); leafHandle = null; }
                if (w32 == 2 || w32 == 3)
                    throw new FileNotFoundException("Anhangsdatei nicht gefunden (Win32=" + w32 + ").");
                if (w32 == 5)
                    throw new UnauthorizedAccessException("Zugriff auf Anhangsdatei verweigert (Win32=5).");
                throw new IOException("Anhangsdatei konnte nicht sicher geoeffnet werden (Win32=" + w32 + ").");
            }
            int fileType = (int)GetFileTypeMethod.Invoke(null, new object[] { leafHandle });
            if (fileType != 1) // FILE_TYPE_DISK
                throw new InvalidOperationException("Anhang ist keine regulaere lokale Datentraegerdatei (FileType=" + fileType + ").");
            var fAttr = GetAttributesOverride != null ? GetAttributesOverride(full) : File.GetAttributes(full);
            if ((fAttr & FileAttributes.ReparsePoint) != 0 || (fAttr & FileAttributes.Directory) != 0)
                throw new InvalidOperationException("Symlink, Junction oder Verzeichnis als Anhangsdatei nicht erlaubt.");
            fs = new FileStream(leafHandle, FileAccess.Read);
            leafHandle = null; // owned by FileStream now
            if (fs.Length > maxBytes)
                throw new InvalidOperationException("Anhangsdatei ueberschreitet die Obergrenze von " + (maxBytes / (1024L * 1024L)) + " MiB.");
            var result = new PinnedSafeFileStream(fs, full, pinned);
            fs = null; // ownership transferred to PinnedSafeFileStream
            return result;
        } catch {
            try { if (fs != null) fs.Dispose(); } catch { }
            try { if (leafHandle != null) leafHandle.Dispose(); } catch { }
            for (int i = pinned.Count - 1; i >= 0; i--) { try { pinned[i].Dispose(); } catch { } }
            throw;
        }
    }

    internal static string[] AllowedAttachmentRoots(Project project) {
        var roots = new List<string>();
        try {
            if (project != null && project.Addresses != null) {
                string att = GetStr(project.Addresses, "AttachmentsFolderPath");
                if (!String.IsNullOrWhiteSpace(att)) roots.Add(att);
                string cache = GetStr(project.Addresses, "CacheFolderPath");
                if (!String.IsNullOrWhiteSpace(cache)) roots.Add(cache);
                string projFolder = GetStr(project.Addresses, "ProjectFolderPath");
                if (!String.IsNullOrWhiteSpace(projFolder)) roots.Add(projFolder);
            }
        } catch { }
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!String.IsNullOrWhiteSpace(localApp)) {
            roots.Add(Path.Combine(localApp, "Swiss Academic Software"));
        }
        string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!String.IsNullOrWhiteSpace(roamingApp)) {
            roots.Add(Path.Combine(roamingApp, "Swiss Academic Software"));
        }
        return roots.ToArray();
    }

    internal static Func<object, string> ResolveLocalPathOverride = null;

    internal static string ExtractLocalPathFromResolved(object resolved) {
        if (resolved == null) return null;
        var uri = resolved as Uri;
        if (uri != null) {
            // Uncached Cloud AttachmentRemote.Resolve() returns a remote https:// Azure Blob Uri (IsFile == false).
            // Never pass a remote URI path ("/container/blob") into local drive validation; let ExportAttachmentAsync call CacheAsync!
            // Local file:// and UNC file:////server/share URIs both have IsFile == true and continue into strict drive/UNC validation.
            return (uri.IsAbsoluteUri && uri.IsFile) ? uri.LocalPath : null;
        }
        object isFileObj = GetProp(resolved, "IsFile");
        if (isFileObj is bool && !((bool)isFileObj)) return null;
        return GetStr(resolved, "LocalPath");
    }

    // P1-2 (10.1-rc6) & P1 (10.1-rc8): Resolve attachment path strings with ZERO pre-pin disk metadata probes,
    // unwrap TargetInvocationException from SDK Resolve() so ONLY unambiguous FileNotFoundException/DirectoryNotFoundException
    // falls through to CacheAsync (never swallowing AccessDenied/IOException/InvalidOperationException), then immediately
    // open via OpenSafeLocalFileRead under the kernel-pinned ancestor directory chain!
    internal static PinnedSafeFileStream TryOpenSafeLocalAttachment(Project project, Location location, bool allowLinkedOptIn, long maxBytes = MaxAttachmentBytes) {
        if (location == null || location.Address == null) return null;
        object addr = location.Address;
        string rt = GetStr(addr, "LinkedResourceType");
        string storage = ClassifyStorage(rt);
        if (storage == "url") return null;
        if (storage == "linked" && !allowLinkedOptIn)
            throw new InvalidOperationException("Verknuepfter Dateianhang (storage=linked) erfordert explizites allowLinked=true.");
        string[] roots = AllowedAttachmentRoots(project);
        bool requireRoot = (storage == "local" || storage == "cloud");
        var candidates = new List<string>();
        string cachePath = GetStr(addr, "CacheFilePath");
        if (!String.IsNullOrWhiteSpace(cachePath)) {
            string safeCand = ValidateSafeLocalPathSyntaxAndDrive(cachePath, roots, requireRoot);
            if (!String.IsNullOrEmpty(safeCand)) candidates.Add(safeCand);
        }
        string orig = GetStr(addr, "OriginalString");
        if (orig.StartsWith("\\\\", StringComparison.Ordinal) || orig.StartsWith("//", StringComparison.Ordinal) ||
            orig.StartsWith("file:////", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("UNC-/Netzwerkpfad in Location.Address gesperrt.");
        if (candidates.Count == 0) {
            try {
                string localPath = null;
                if (ResolveLocalPathOverride != null) {
                    localPath = ResolveLocalPathOverride(addr);
                } else {
                    var resolveMethod = addr.GetType().GetMethod("Resolve", Type.EmptyTypes);
                    if (resolveMethod != null) {
                        object resolved = resolveMethod.Invoke(addr, null);
                        localPath = ExtractLocalPathFromResolved(resolved);
                    }
                }
                if (!String.IsNullOrWhiteSpace(localPath)) {
                    string safeCand = ValidateSafeLocalPathSyntaxAndDrive(localPath, roots, requireRoot);
                    if (!String.IsNullOrEmpty(safeCand)) candidates.Add(safeCand);
                }
            } catch (System.Reflection.TargetInvocationException tie) {
                Exception inner = tie.InnerException ?? tie;
                if (!(inner is FileNotFoundException) && !(inner is DirectoryNotFoundException))
                    throw new IOException("SDK-Pfadaufloesung (Resolve) fuer Anhang fehlgeschlagen: " + inner.Message, inner);
            } catch (FileNotFoundException) {
                // Only unambiguous file-not-found may fall through to CacheAsync for cloud attachments
            } catch (DirectoryNotFoundException) {
                // Only unambiguous path-not-found may fall through to CacheAsync for cloud attachments
            }
        }
        foreach (string cand in candidates) {
            try {
                return OpenSafeLocalFileRead(cand, roots, requireRoot, maxBytes);
            } catch (FileNotFoundException) {
                continue;
            } catch (DirectoryNotFoundException) {
                continue;
            }
            // P1 (10.1-rc7): NEVER treat access denied, sharing/lock violations, ReparsePoints or pinning errors
            // as "not cached yet" — let UnauthorizedAccessException, IOException and InvalidOperationException abort BEFORE CacheAsync!
        }
        return null;
    }

    internal static string ResolveLocalAttachmentPath(Project project, Location location, bool allowLinkedOptIn = false, bool throwOnUnsafe = true) {
        if (location == null || location.Address == null) return "";
        object addr = location.Address;
        string rt = GetStr(addr, "LinkedResourceType");
        string storage = ClassifyStorage(rt);
        // P3: Never call Resolve() on web URLs (RemoteUri).
        if (storage == "url") return "";
        if (storage == "linked" && !allowLinkedOptIn) {
            if (throwOnUnsafe) throw new InvalidOperationException("Verknuepfter Dateianhang (storage=linked) erfordert explizites allowLinked=true.");
            return "";
        }
        string[] roots = AllowedAttachmentRoots(project);
        bool requireRoot = (storage == "local" || storage == "cloud");
        string cachePath = GetStr(addr, "CacheFilePath");
        if (!String.IsNullOrWhiteSpace(cachePath)) {
            try {
                string safe = ValidateSafeLocalPath(cachePath, roots, requireRoot);
                if (!String.IsNullOrEmpty(safe) && File.Exists(safe)) return safe;
            } catch {
                if (throwOnUnsafe) throw;
                return "";
            }
        }
        // Check OriginalString for UNC before calling Resolve() so Resolve() never touches SMB!
        string orig = GetStr(addr, "OriginalString");
        if (orig.StartsWith("\\\\", StringComparison.Ordinal) || orig.StartsWith("//", StringComparison.Ordinal) ||
            orig.StartsWith("file:////", StringComparison.OrdinalIgnoreCase)) {
            if (throwOnUnsafe) throw new InvalidOperationException("UNC-/Netzwerkpfad in Location.Address gesperrt.");
            return "";
        }
        try {
            var resolveMethod = addr.GetType().GetMethod("Resolve", Type.EmptyTypes);
            if (resolveMethod != null) {
                object resolved = resolveMethod.Invoke(addr, null);
                string localPath = ExtractLocalPathFromResolved(resolved);
                if (!String.IsNullOrWhiteSpace(localPath)) {
                    string safe = ValidateSafeLocalPath(localPath, roots, requireRoot);
                    if (!String.IsNullOrEmpty(safe) && File.Exists(safe)) return safe;
                }
            }
        } catch (InvalidOperationException) {
            if (throwOnUnsafe) throw;
            return "";
        } catch { }
        return "";
    }

    // --- 1. SDK Diagnostics (Read-Only) ---

    public static void DescribeType(XmlElement command, XmlElement result) {
        string typeName = (command.GetAttribute("typeName") ?? "").Trim();
        if (String.IsNullOrEmpty(typeName)) throw new InvalidOperationException("typeName erforderlich.");
        // P2-9: Only inspect already-loaded assemblies; never load arbitrary assemblies from user input.
        var type = FindLoadedType(typeName);
        if (type == null) throw new InvalidOperationException("Typ nicht in geladenen SDK-Assemblies gefunden: " + typeName);
        var doc = result.OwnerDocument;
        var node = doc.CreateElement("type");
        node.SetAttribute("name", SafeAttr(type.Name));
        node.SetAttribute("fullName", SafeAttr(type.FullName ?? type.Name));
        node.SetAttribute("assembly", SafeAttr(type.Assembly.GetName().Name));
        node.SetAttribute("isEnum", type.IsEnum ? "true" : "false");
        node.SetAttribute("baseType", SafeAttr(type.BaseType == null ? "" : type.BaseType.FullName));
        if (type.IsEnum) {
            var ev = doc.CreateElement("enumValues");
            foreach (string name in Enum.GetNames(type).Take(200)) {
                var item = doc.CreateElement("value");
                item.SetAttribute("name", SafeAttr(name));
                ev.AppendChild(item);
            }
            node.AppendChild(ev);
        }
        var props = doc.CreateElement("properties");
        System.Reflection.PropertyInfo[] propArr;
        try { propArr = type.GetProperties(AnyPublic); } catch { propArr = new System.Reflection.PropertyInfo[0]; }
        foreach (var p in propArr.OrderBy(x => x.Name, StringComparer.Ordinal).Take(200)) {
            string pTypeName;
            try { pTypeName = p.PropertyType.Name; } catch { continue; }
            var pe = doc.CreateElement("property");
            pe.SetAttribute("name", SafeAttr(p.Name));
            pe.SetAttribute("type", SafeAttr(pTypeName));
            pe.SetAttribute("canRead", p.CanRead ? "true" : "false");
            pe.SetAttribute("canWrite", p.CanWrite ? "true" : "false");
            props.AppendChild(pe);
        }
        node.AppendChild(props);
        var methods = doc.CreateElement("methods");
        System.Reflection.MethodInfo[] methArr;
        try { methArr = type.GetMethods(AnyPublic); } catch { methArr = new System.Reflection.MethodInfo[0]; }
        foreach (var m in methArr
            .Where(x => !x.IsSpecialName && x.DeclaringType != typeof(object))
            .OrderBy(x => x.Name, StringComparer.Ordinal).Take(200)) {
            string retName, paramSig;
            try {
                retName = m.ReturnType.Name;
                paramSig = String.Join(", ", m.GetParameters().Select(pr => pr.ParameterType.Name + " " + pr.Name).ToArray());
            } catch { continue; }
            var me = doc.CreateElement("method");
            me.SetAttribute("name", SafeAttr(m.Name));
            me.SetAttribute("returnType", SafeAttr(retName));
            me.SetAttribute("isStatic", m.IsStatic ? "true" : "false");
            me.SetAttribute("parameters", SafeAttr(paramSig));
            methods.AppendChild(me);
        }
        node.AppendChild(methods);
        var ctors = doc.CreateElement("constructors");
        foreach (var ci in type.GetConstructors(InstPublic).Take(50)) {
            string paramSig;
            try { paramSig = String.Join(", ", ci.GetParameters().Select(pr => pr.ParameterType.Name + " " + pr.Name).ToArray()); } catch { continue; }
            var ce = doc.CreateElement("constructor");
            ce.SetAttribute("parameters", SafeAttr(paramSig));
            ctors.AppendChild(ce);
        }
        node.AppendChild(ctors);
        result.AppendChild(node);
    }

    public static void FindMembers(XmlElement command, XmlElement result) {
        string query = (command.GetAttribute("query") ?? "").Trim();
        if (query.Length < 2) throw new InvalidOperationException("Suchbegriff (query) mit mindestens 2 Zeichen erforderlich.");
        int limit = ParseLimit(command.GetAttribute("limit"), 100, 200);
        var doc = result.OwnerDocument;
        int found = 0;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) {
            string an = asm.GetName().Name ?? "";
            if (!an.StartsWith("SwissAcademic", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(an, "PDFNet", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var t in SafeGetTypes(asm).Where(x => x.IsPublic).OrderBy(x => x.FullName, StringComparer.Ordinal)) {
                if (found >= limit) break;
                System.Reflection.PropertyInfo[] props;
                try { props = t.GetProperties(AnyPublic); } catch { continue; }
                foreach (var p in props) {
                    if (found >= limit) break;
                    if (p.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string sig;
                    try { sig = p.PropertyType.Name + (p.CanWrite ? " {get;set;}" : " {get;}"); } catch { continue; }
                    var el = doc.CreateElement("member");
                    el.SetAttribute("kind", "property");
                    el.SetAttribute("type", SafeAttr(t.FullName ?? t.Name));
                    el.SetAttribute("name", SafeAttr(p.Name));
                    el.SetAttribute("signature", SafeAttr(sig));
                    result.AppendChild(el);
                    found++;
                }
                System.Reflection.MethodInfo[] methods;
                try { methods = t.GetMethods(AnyPublic); } catch { continue; }
                foreach (var m in methods) {
                    if (found >= limit) break;
                    if (m.IsSpecialName || m.DeclaringType == typeof(object)) continue;
                    if (m.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    string sig;
                    try { sig = m.ReturnType.Name + "(" + String.Join(", ", m.GetParameters().Select(pr => pr.ParameterType.Name).ToArray()) + ")"; } catch { continue; }
                    var el = doc.CreateElement("member");
                    el.SetAttribute("kind", "method");
                    el.SetAttribute("type", SafeAttr(t.FullName ?? t.Name));
                    el.SetAttribute("name", SafeAttr(m.Name));
                    el.SetAttribute("signature", SafeAttr(sig));
                    result.AppendChild(el);
                    found++;
                }
            }
            if (found >= limit) break;
        }
        result.SetAttribute("count", found.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static string RedactLocalPathIfPathLike(string text) {
        if (String.IsNullOrEmpty(text)) return "";
        if ((text.Length >= 3 && Char.IsLetter(text[0]) && text[1] == ':' && (text[2] == '\\' || text[2] == '/')) ||
            text.StartsWith("\\\\", StringComparison.Ordinal)) {
            try { return "[redacted-path]\\" + Path.GetFileName(text); } catch { return "[redacted-path]"; }
        }
        return text;
    }

    // P1-11: Explicit read-safe property whitelist per entity kind so inspect-object never invokes arbitrary/lazy getters.
    static readonly Dictionary<string, HashSet<string>> SafeInspectWhitelist = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal) {
        { "reference", new HashSet<string>(StringComparer.Ordinal) { "Id", "ReferenceType", "Title", "Subtitle", "TitleSupplement", "Year", "YearResolved", "Edition", "PlaceOfPublication", "PageRange", "Volume", "Number", "Doi", "Isbn", "OnlineAddress", "ShortTitle", "ShortTitleUpdateType", "CitationKey", "CitationKeyUpdateType", "SpecificField1", "CustomField2", "CreatedOn", "ModifiedOn", "Authors", "Editors", "Categories", "Groups", "Keywords", "Locations", "Quotations", "Tasks" } },
        { "knowledgeItem", new HashSet<string>(StringComparer.Ordinal) { "Id", "KnowledgeItemType", "QuotationType", "CoreStatement", "CoreStatementUpdateType", "Text", "TextSourceTextFormat", "TextComplexity", "PageRange", "QuotationIndex", "CreatedOn", "ModifiedOn", "Categories", "Groups", "Keywords" } },
        { "thought", new HashSet<string>(StringComparer.Ordinal) { "Id", "KnowledgeItemType", "CoreStatement", "CoreStatementUpdateType", "Text", "TextSourceTextFormat", "TextComplexity", "CreatedOn", "ModifiedOn", "Categories", "Groups", "Keywords" } },
        { "category", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "Description", "CreatedOn", "ModifiedOn", "Categories", "KnowledgeItems" } },
        { "location", new HashSet<string>(StringComparer.Ordinal) { "Id", "LocationType", "Notes", "CallNumber", "CreatedOn", "ModifiedOn" } },
        { "person", new HashSet<string>(StringComparer.Ordinal) { "Id", "LastName", "FirstName", "MiddleName", "Prefix", "Suffix", "Sex", "IsOrganization", "Protected", "CreatedOn", "ModifiedOn" } },
        { "periodical", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "StandardAbbreviation", "UserAbbreviation1", "UserAbbreviation2", "Issn", "Eissn", "Pagination", "Protected", "ReferenceCount", "CreatedOn", "ModifiedOn" } },
        { "publisher", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "CreatedOn", "ModifiedOn" } },
        { "seriesTitle", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "CreatedOn", "ModifiedOn" } },
        { "group", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "CreatedOn", "ModifiedOn" } },
        { "keyword", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "CreatedOn", "ModifiedOn" } },
        { "task", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "Notes", "State", "Importance", "DueDate", "AssignedTo", "CreatedOn", "ModifiedOn" } },
        { "savedSearch", new HashSet<string>(StringComparer.Ordinal) { "Id", "Name", "Query" } }
    };

    public static void InspectObject(Project project, XmlElement command, XmlElement result, CloudWriteSafety safety = null) {
        string kind = (command.GetAttribute("kind") ?? "").Trim();
        string id = (command.GetAttribute("id") ?? "").Trim();
        HashSet<string> whitelist;
        if (!SafeInspectWhitelist.TryGetValue(kind, out whitelist))
            throw new InvalidOperationException("Unbekannter oder nicht freigegebener inspect-object Typ: " + kind);
        object target = ResolveInspectTarget(project, kind, id);
        bool dirtyBefore = project.IsDirty;
        int unsavedBefore = SafeUnsavedChangesCount(project);
        var doc = result.OwnerDocument;
        result.SetAttribute("kind", SafeAttr(kind));
        result.SetAttribute("id", SafeAttr(id));
        result.SetAttribute("clrType", SafeAttr(target.GetType().FullName ?? target.GetType().Name));
        try {
            if (kind == "periodical" && whitelist.Contains("ReferenceCount")) {
                var count = doc.CreateElement("property");
                count.SetAttribute("name", "ReferenceCount");
                count.SetAttribute("type", "Int32");
                CitaviMacro.WriteScalar(count, ((Periodical)target).References.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                result.AppendChild(count);
            }
            foreach (var p in target.GetType().GetProperties(InstPublic).OrderBy(x => x.Name, StringComparer.Ordinal)) {
                if (!p.CanRead || p.GetIndexParameters().Length != 0) continue;
                if (!whitelist.Contains(p.Name) || InspectSkipProperties.Contains(p.Name)) continue;
                object val;
                try { val = p.GetValue(target, null); } catch { continue; }
                var el = doc.CreateElement("property");
                el.SetAttribute("name", SafeAttr(p.Name));
                el.SetAttribute("type", SafeAttr(p.PropertyType.Name));
                if (val == null) {
                    el.SetAttribute("isNull", "true");
                } else if (val is string || val.GetType().IsPrimitive || val is Enum || val is Guid || val is DateTime || val is DateTimeOffset || val is decimal) {
                    string s = Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    CitaviMacro.WriteScalar(el, RedactLocalPathIfPathLike(s));
                } else if (val is System.Collections.ICollection) {
                    el.SetAttribute("count", ((System.Collections.ICollection)val).Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                } else if (val is System.Collections.IEnumerable) {
                    int c = 0;
                    foreach (object ignored in (System.Collections.IEnumerable)val) { c++; if (c >= 1000) break; }
                    el.SetAttribute("count", c.ToString(System.Globalization.CultureInfo.InvariantCulture));
                } else {
                    object orig = GetProp(val, "OriginalString");
                    string text = orig is string ? RedactLocalPathIfPathLike((string)orig) : RedactLocalPathIfPathLike(Convert.ToString(val, System.Globalization.CultureInfo.InvariantCulture) ?? "");
                    if (text.Length > 500) text = text.Substring(0, 500);
                    CitaviMacro.WriteScalar(el, text);
                }
                result.AppendChild(el);
            }
        } finally {
            if (project.IsDirty != dirtyBefore || SafeUnsavedChangesCount(project) != unsavedBefore) {
                if (safety != null) safety.RelationOperationFailed();
                throw new InvalidOperationException("inspect-object hat unerwartet Projektzustand veraendert.");
            }
        }
    }

    static object ResolveInspectTarget(Project project, string kind, string id) {
        Guid g;
        if (!Guid.TryParseExact(id ?? "", "D", out g)) throw new InvalidOperationException("Objekt-ID ungueltig: " + id);
        if (kind == "reference") return FindRef(project, id);
        if (kind == "knowledgeItem" || kind == "thought") return FindKnowledgeItem(project, id);
        if (kind == "category") return FindCategory(project, id);
        if (kind == "location") {
            foreach (var r in project.References) {
                var l = r.Locations.FirstOrDefault(x => x.Id == g);
                if (l != null) return l;
            }
            throw new InvalidOperationException("Location-ID nicht im Projekt: " + id);
        }
        if (kind == "task") {
            var t = project.AllTaskItems.FirstOrDefault(x => x.Id == g);
            if (t == null) throw new InvalidOperationException("Task-ID nicht im Projekt: " + id);
            return t;
        }
        if (kind == "person") {
            var x = project.Persons.FirstOrDefault(i => i.Id == g);
            if (x == null) throw new InvalidOperationException("Person-ID nicht im Projekt: " + id);
            return x;
        }
        if (kind == "periodical") {
            var x = project.Periodicals.FirstOrDefault(i => i.Id == g);
            if (x == null) throw new InvalidOperationException("Periodical-ID nicht im Projekt: " + id);
            return x;
        }
        if (kind == "group") {
            var x = project.Groups.FirstOrDefault(i => i.Id == g);
            if (x == null) throw new InvalidOperationException("Group-ID nicht im Projekt: " + id);
            return x;
        }
        if (kind == "keyword") {
            var x = project.Keywords.FirstOrDefault(i => i.Id == g);
            if (x == null) throw new InvalidOperationException("Keyword-ID nicht im Projekt: " + id);
            return x;
        }
        throw new InvalidOperationException("Unbekannter inspect-object kind: " + kind);
    }

    // --- 2. Structured Read Queries ---

    public static void ListCategoriesTree(Project project, XmlElement result) {
        var doc = result.OwnerDocument;
        var counts = new Dictionary<Guid, int>();
        foreach (var r in project.References) {
            foreach (var c in r.Categories) {
                int n;
                counts.TryGetValue(c.Id, out n);
                counts[c.Id] = n + 1;
            }
        }
        int total = 0;
        foreach (var rootCat in project.Categories) {
            result.AppendChild(BuildCategoryNode(doc, rootCat, counts, ref total));
        }
        result.SetAttribute("totalCategories", total.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static XmlElement BuildCategoryNode(XmlDocument doc, Category cat, Dictionary<Guid, int> refCounts, ref int total) {
        total++;
        var el = doc.CreateElement("category");
        el.SetAttribute("id", cat.Id.ToString());
        el.SetAttribute("name", SafeAttr(cat.Name ?? ""));
        el.SetAttribute("classification", SafeAttr(GetStr(cat, "Classification")));
        int rc;
        refCounts.TryGetValue(cat.Id, out rc);
        el.SetAttribute("referenceCount", rc.ToString(System.Globalization.CultureInfo.InvariantCulture));
        el.SetAttribute("knowledgeItemCount", cat.KnowledgeItems.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var child in cat.Categories) {
            el.AppendChild(BuildCategoryNode(doc, child, refCounts, ref total));
        }
        return el;
    }

    public static void ListKnowledgeItems(Project project, XmlElement command, XmlElement result) {
        string kind = (command.GetAttribute("kind") ?? "").Trim();
        string id = (command.GetAttribute("id") ?? "").Trim();
        int offset = ParseOffset(command.GetAttribute("offset"));
        int limit = ParseLimit(command.GetAttribute("limit"), 50, 200);
        IEnumerable<KnowledgeItem> items;
        if (kind == "thoughts") {
            items = project.Thoughts;
            result.SetAttribute("scope", "thoughts");
        } else {
            var r = FindRef(project, id);
            items = r.Quotations;
            result.SetAttribute("scope", "reference");
            result.SetAttribute("referenceId", r.Id.ToString());
        }
        var all = items.ToArray();
        result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var highlightLinks = new Dictionary<Guid, List<string>>();
        foreach (var link in project.EntityLinks) {
            if (link.Indication == EntityLink.PdfKnowledgeItemIndication && link.Source is KnowledgeItem && link.Target != null) {
                var kiId = ((KnowledgeItem)link.Source).Id;
                List<string> list;
                if (!highlightLinks.TryGetValue(kiId, out list)) { list = new List<string>(); highlightLinks[kiId] = list; }
                list.Add(GetGuidStr(link.Target));
            }
        }
        var doc = result.OwnerDocument;
        foreach (var ki in all.Skip(offset).Take(limit)) {
            var el = doc.CreateElement("knowledgeItem");
            el.SetAttribute("id", ki.Id.ToString());
            el.SetAttribute("knowledgeItemType", SafeAttr(ki.KnowledgeItemType.ToString()));
            el.SetAttribute("quotationType", SafeAttr(ki.QuotationType.ToString()));
            el.SetAttribute("coreStatementUpdateType", SafeAttr(GetStr(ki, "CoreStatementUpdateType")));
            el.SetAttribute("pageRange", SafeAttr(GetStr(ki, "PageRange")));
            el.SetAttribute("referenceId", ki.Reference == null ? "" : ki.Reference.Id.ToString());
            AppendScalarChild(el, "coreStatement", ki.CoreStatement ?? "");
            AppendScalarChild(el, "text", ki.Text ?? "");
            el.SetAttribute("categoryIds", String.Join(",", ki.Categories.Select(x => x.Id.ToString()).ToArray()));
            el.SetAttribute("keywordIds", String.Join(",", ki.Keywords.Select(x => x.Id.ToString()).ToArray()));
            el.SetAttribute("groupIds", String.Join(",", ki.Groups.Select(x => x.Id.ToString()).ToArray()));
            List<string> hlIds;
            if (highlightLinks.TryGetValue(ki.Id, out hlIds)) el.SetAttribute("highlightAnnotationIds", String.Join(",", hlIds.ToArray()));
            result.AppendChild(el);
        }
    }

    public static void ListOrganizer(Project project, XmlElement command, XmlElement result) {
        var cat = FindCategory(project, command.GetAttribute("id"));
        result.SetAttribute("categoryId", cat.Id.ToString());
        result.SetAttribute("categoryName", SafeAttr(cat.Name ?? ""));
        object autoSort = GetProp(cat.KnowledgeItems, "AutoSort");
        result.SetAttribute("autoSort", autoSort is bool ? (((bool)autoSort) ? "true" : "false") : "");
        result.SetAttribute("total", cat.KnowledgeItems.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var doc = result.OwnerDocument;
        int pos = 0;
        foreach (var ki in cat.KnowledgeItems) {
            var el = doc.CreateElement("item");
            el.SetAttribute("position", (pos++).ToString(System.Globalization.CultureInfo.InvariantCulture));
            el.SetAttribute("id", ki.Id.ToString());
            el.SetAttribute("knowledgeItemType", SafeAttr(ki.KnowledgeItemType.ToString()));
            el.SetAttribute("quotationType", SafeAttr(ki.QuotationType.ToString()));
            el.SetAttribute("referenceId", ki.Reference == null ? "" : ki.Reference.Id.ToString());
            el.SetAttribute("pageRange", SafeAttr(GetStr(ki, "PageRange")));
            AppendScalarChild(el, "coreStatement", ki.CoreStatement ?? "");
            result.AppendChild(el);
        }
    }

    public static void ListProjectEntities(Project project, XmlElement command, XmlElement result) {
        string kind = (command.GetAttribute("kind") ?? "").Trim();
        string query = (command.GetAttribute("query") ?? "").Trim();
        int offset = ParseOffset(command.GetAttribute("offset"));
        int limit = ParseLimit(command.GetAttribute("limit"), 50, 200);
        var doc = result.OwnerDocument;
        result.SetAttribute("kind", SafeAttr(kind));
        Func<string[], bool> matchesQuery = delegate(string[] fields) {
            if (String.IsNullOrEmpty(query)) return true;
            foreach (string f in fields) {
                if (!String.IsNullOrEmpty(f) && f.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        };
        if (kind == "persons") {
            var all = project.Persons.Where(p => matchesQuery(new[] {
                p.LastName ?? "", p.FirstName ?? "", p.MiddleName ?? "", p.Prefix ?? "", p.Suffix ?? "", p.FullName ?? "", p.Abbreviation ?? ""
            })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var p in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("person");
                el.SetAttribute("id", p.Id.ToString());
                el.SetAttribute("lastName", SafeAttr(p.LastName ?? ""));
                el.SetAttribute("firstName", SafeAttr(p.FirstName ?? ""));
                el.SetAttribute("middleName", SafeAttr(p.MiddleName ?? ""));
                el.SetAttribute("prefix", SafeAttr(p.Prefix ?? ""));
                el.SetAttribute("suffix", SafeAttr(p.Suffix ?? ""));
                el.SetAttribute("fullName", SafeAttr(p.FullName ?? ""));
                el.SetAttribute("abbreviation", SafeAttr(p.Abbreviation ?? ""));
                el.SetAttribute("sex", SafeAttr(p.Sex.ToString()));
                el.SetAttribute("isOrganization", p.IsOrganization ? "true" : "false");
                result.AppendChild(el);
            }
        } else if (kind == "periodicals") {
            var all = project.Periodicals.Where(p => matchesQuery(new[] { p.Name ?? "", p.StandardAbbreviation, p.UserAbbreviation1, p.UserAbbreviation2, GetStr(p, "Issn"), GetStr(p, "Eissn") })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var p in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("periodical");
                el.SetAttribute("id", p.Id.ToString());
                el.SetAttribute("name", SafeAttr(p.Name ?? ""));
                el.SetAttribute("issn", SafeAttr(GetStr(p, "Issn")));
                el.SetAttribute("eissn", SafeAttr(GetStr(p, "Eissn")));
                el.SetAttribute("standardAbbreviation", SafeAttr(p.StandardAbbreviation ?? ""));
                el.SetAttribute("userAbbreviation1", SafeAttr(p.UserAbbreviation1 ?? ""));
                el.SetAttribute("userAbbreviation2", SafeAttr(p.UserAbbreviation2 ?? ""));
                el.SetAttribute("pagination", p.Pagination.ToString());
                el.SetAttribute("protected", p.Protected ? "true" : "false");
                el.SetAttribute("referenceCount", p.References.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                result.AppendChild(el);
            }
        } else if (kind == "publishers") {
            var all = project.Publishers.Where(p => matchesQuery(new[] { p.Name ?? "" })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var p in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("publisher");
                el.SetAttribute("id", p.Id.ToString());
                el.SetAttribute("name", SafeAttr(p.Name ?? ""));
                result.AppendChild(el);
            }
        } else if (kind == "seriesTitles") {
            var all = project.SeriesTitles.Where(s => matchesQuery(new[] { s.Name ?? "" })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var s in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("seriesTitle");
                el.SetAttribute("id", s.Id.ToString());
                el.SetAttribute("name", SafeAttr(s.Name ?? ""));
                result.AppendChild(el);
            }
        } else if (kind == "groups") {
            var all = project.Groups.Where(g => matchesQuery(new[] { g.Name ?? "" })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var g in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("group");
                el.SetAttribute("id", g.Id.ToString());
                el.SetAttribute("name", SafeAttr(g.Name ?? ""));
                result.AppendChild(el);
            }
        } else if (kind == "keywords") {
            var all = project.Keywords.Where(k => matchesQuery(new[] { k.Name ?? "" })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var k in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("keyword");
                el.SetAttribute("id", k.Id.ToString());
                el.SetAttribute("name", SafeAttr(k.Name ?? ""));
                result.AppendChild(el);
            }
        } else if (kind == "tasks") {
            var all = project.AllTaskItems.Where(t => matchesQuery(new[] { t.Name ?? "", GetStr(t, "Notes"), GetStr(t, "AssignedTo") })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var t in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("task");
                el.SetAttribute("id", t.Id.ToString());
                el.SetAttribute("name", SafeAttr(t.Name ?? ""));
                el.SetAttribute("referenceId", t.Reference == null ? "" : t.Reference.Id.ToString());
                el.SetAttribute("state", SafeAttr(GetStr(t, "State")));
                el.SetAttribute("importance", SafeAttr(GetStr(t, "Importance")));
                el.SetAttribute("dueDate", SafeAttr(GetStr(t, "DueDate")));
                el.SetAttribute("assignedTo", SafeAttr(GetStr(t, "AssignedTo")));
                AppendScalarChild(el, "notes", GetStr(t, "Notes"));
                result.AppendChild(el);
            }
        } else if (kind == "savedSearches") {
            var ssCol = GetProp(project.ProjectSettings, "SavedSearches") as System.Collections.IEnumerable;
            var all = (ssCol == null ? new object[0] : ssCol.Cast<object>()).Where(s => matchesQuery(new[] { GetStr(s, "Name"), GetStr(s, "Query") })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var s in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("savedSearch");
                el.SetAttribute("name", SafeAttr(GetStr(s, "Name")));
                el.SetAttribute("matchCase", SafeAttr(GetStr(s, "MatchCase")));
                el.SetAttribute("matchWholeWord", SafeAttr(GetStr(s, "MatchWholeWord")));
                AppendScalarChild(el, "query", GetStr(s, "Query"));
                result.AppendChild(el);
            }
        } else if (kind == "referenceLinks") {
            var all = project.EntityLinks.Where(l => (l.Indication == EntityLink.ReferenceLinkIndication || (l.Source is Reference && l.Target is Reference)) && matchesQuery(new[] { l.Indication ?? "", GetStr(l, "Notes") })).ToArray();
            result.SetAttribute("total", all.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (var l in all.Skip(offset).Take(limit)) {
                var el = doc.CreateElement("referenceLink");
                el.SetAttribute("id", l.Id.ToString());
                el.SetAttribute("sourceId", GetGuidStr(l.Source));
                el.SetAttribute("targetId", GetGuidStr(l.Target));
                el.SetAttribute("indication", SafeAttr(l.Indication ?? ""));
                el.SetAttribute("relationType", SafeAttr(GetStr(l, "RelationType")));
                el.SetAttribute("sourceData", SafeAttr(GetStr(l, "SourceData")));
                AppendScalarChild(el, "notes", GetStr(l, "Notes"));
                result.AppendChild(el);
            }
        } else {
            throw new InvalidOperationException("Unbekannter list-project-entities kind: " + kind);
        }
    }

    internal static object ResolveProjectUserSettings(Project project) {
        object pus = GetProp(project, "ProjectUserSettings");
        if (pus != null) return pus;
        object engine = project.Engine;
        if (engine != null) {
            pus = GetProp(engine, "ProjectUserSettings");
            if (pus != null) return pus;
        }
        return null;
    }

    internal static string ActiveCitationStyleId(Project project) {
        object settings = ResolveProjectUserSettings(project);
        if (settings == null) return "";
        object activeStyle = GetProp(settings, "CitationStyle");
        return activeStyle != null ? GetGuidStr(activeStyle) : GetStr(settings, "CitationStyleId");
    }

    // Render individual bibliography entries with already-loaded SDK styles. Do not load
    // arbitrary files, switch the project's style, or execute custom style macros.
    public static void RenderBibliography(Project project, XmlElement command, XmlElement result) {
        Guid requested;
        if (!Guid.TryParseExact(command.GetAttribute("styleId"), "D", out requested) || requested == Guid.Empty)
            throw new InvalidOperationException("Ungültige Stil-ID.");
        var ids = command.GetAttribute("referenceIds").Split(',');
        if (ids.Length < 1 || ids.Length > 50 || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Length)
            throw new InvalidOperationException("1 bis 50 unterschiedliche Titel angeben.");
        var selection = new List<Reference>();
        foreach (string raw in ids) {
            Guid id;
            if (!Guid.TryParseExact(raw, "D", out id)) throw new InvalidOperationException("Ungültige Titel-ID.");
            var r = project.References.SingleOrDefault(x => x.Id == id);
            if (r == null) throw new InvalidOperationException("Titel im Projekt nicht gefunden: " + raw);
            selection.Add(r);
        }
        var manager = project.Engine.CitationStyleManager;
        var style = manager.CitationStyles.SingleOrDefault(x => x.Id == requested);
        if (style == null) {
            var active = GetProp(ResolveProjectUserSettings(project), "CitationStyle") as SwissAcademic.Citavi.Citations.CitationStyle;
            if (active != null && active.Id == requested) style = active;
        }
        if (style == null)
            throw new InvalidOperationException("Stil nicht geladen. Öffne ihn zuerst in Citavi und prüfe die Stil-ID mit get_citation_style.");
        result.SetAttribute("styleId", requested.ToString());
        result.SetAttribute("styleName", SafeAttr(style.Name));
        result.SetAttribute("hasCompilationErrors", style.HasCompilationErrors ? "true" : "false");
        if (style.HasCompilationErrors) {
            foreach(var filter in style.GetUncompilableComponentPartFilters()) {
                var item = result.OwnerDocument.CreateElement("issue");
                item.SetAttribute("kind", "filter"); item.SetAttribute("name", SafeAttr(filter.Name));
                result.AppendChild(item);
            }
            foreach(var condition in style.GetUncompilableCustomTemplateConditions()) {
                var item = result.OwnerDocument.CreateElement("issue");
                item.SetAttribute("kind", "condition"); item.SetAttribute("name", SafeAttr(condition.Name));
                result.AppendChild(item);
            }
            result.SetAttribute("state", "compilation-errors"); return;
        }
        if (style.ComponentParts.Any(x => x.IsFilterActivated && !String.IsNullOrWhiteSpace(x.FilterCode)) ||
            style.CustomTemplateConditions.Any(x => !x.IsBuiltInCondition && !String.IsNullOrWhiteSpace(x.MacroCode))) {
            result.SetAttribute("state", "custom-code-disabled"); return;
        }
        bool dirty = project.IsDirty;
        int unsaved = SafeUnsavedChangesCount(project);
        int remaining = 200000;
        foreach (var reference in selection) {
            var entry = result.OwnerDocument.CreateElement("entry");
            entry.SetAttribute("referenceId", reference.Id.ToString());
            var template = style.FindTemplateForReference(reference, SwissAcademic.Citavi.Citations.RuleSetType.Bibliography);
            if (template == null) throw new InvalidOperationException("Literaturvorlage fehlt für " + reference.Id);
            foreach (var unit in template.GetTextUnits(reference)) {
                string value = unit.Text ?? "";
                if (value.Length == 0) continue;
                remaining -= value.Length + 128;
                if (remaining < 0) throw new InvalidOperationException("Ausgabe zu lang. Weniger Titel auswählen.");
                var run = result.OwnerDocument.CreateElement("run");
                run.SetAttribute("format", unit.FontStyle.ToString());
                CitaviMacro.WriteScalar(run, value);
                entry.AppendChild(run);
            }
            result.AppendChild(entry);
        }
        if (project.IsDirty != dirty || SafeUnsavedChangesCount(project) != unsaved)
            throw new InvalidOperationException("Projektzustand bei der Vorschau verändert. Projekt prüfen.");
        result.SetAttribute("state", "rendered");
    }

    public static void GetCitationStyle(Project project, XmlElement command, XmlElement result) {
        int limit = ParseLimit(command.GetAttribute("limit"), 100, 200);
        object settings = ResolveProjectUserSettings(project);
        object activeStyle = settings == null ? null : GetProp(settings, "CitationStyle");
        string activeId = activeStyle != null ? GetGuidStr(activeStyle) : (settings == null ? "" : GetStr(settings, "CitationStyleId"));
        string activeName = activeStyle != null ? GetStr(activeStyle, "Name") : "";
        result.SetAttribute("activeStyleId", SafeAttr(activeId));
        result.SetAttribute("activeStyleName", SafeAttr(activeName));
        foreach (var available in project.Engine.CitationStyleManager.CitationStyles.Take(limit)) {
            var item = result.OwnerDocument.CreateElement("loadedStyle");
            item.SetAttribute("id", available.Id.ToString());
            item.SetAttribute("name", SafeAttr(available.Name));
            result.AppendChild(item);
        }
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string dir7 = Path.Combine(docs, "Citavi 7", "Custom Citation Styles");
        string dir6 = Path.Combine(docs, "Citavi 6", "Custom Citation Styles");
        result.SetAttribute("customStylesDir7", SafeAttr(dir7));
        result.SetAttribute("customStylesDir7Exists", Directory.Exists(dir7) ? "true" : "false");
        result.SetAttribute("customStylesDir6", SafeAttr(dir6));
        result.SetAttribute("customStylesDir6Exists", Directory.Exists(dir6) ? "true" : "false");
        object manager = project.Engine == null ? null : GetProp(project.Engine, "CitationStyleManager");
        var known = manager == null ? null : GetProp(manager, "KnownCitationStyles") as System.Collections.IEnumerable;
        var doc = result.OwnerDocument;
        int count = 0;
        if (known != null) {
            foreach (object style in known) {
                if (count >= limit) break;
                var el = doc.CreateElement("style");
                el.SetAttribute("id", SafeAttr(GetGuidStr(style)));
                el.SetAttribute("name", SafeAttr(GetStr(style, "Name")));
                result.AppendChild(el);
                count++;
            }
        }
        result.SetAttribute("knownCount", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public static void FindCitaviDuplicates(Project project, XmlElement command, XmlElement result) {
        string singleId = (command.GetAttribute("id") ?? "").Trim();
        int limit = ParseLimit(command.GetAttribute("limit"), 100, 200);
        var refs = project.References.ToList();
        var targets = String.IsNullOrEmpty(singleId) ? refs : new List<Reference> { FindRef(project, singleId) };
        var comparerType = FindLoadedType("SwissAcademic.Citavi.ReferenceDuplicateComparer");
        if (comparerType == null) throw new InvalidOperationException("ReferenceDuplicateComparer im Citavi-SDK nicht gefunden.");
        object comparer = Activator.CreateInstance(comparerType, new object[] { refs });
        var method = comparerType.GetMethod("GetDuplicatesInCache", new[] { typeof(Reference), typeof(bool) });
        if (method == null) throw new InvalidOperationException("ReferenceDuplicateComparer.GetDuplicatesInCache nicht gefunden.");
        var doc = result.OwnerDocument;
        var seenPairs = new HashSet<string>(StringComparer.Ordinal);
        int groupCount = 0;
        foreach (var r in targets) {
            if (groupCount >= limit) break;
            var matches = method.Invoke(comparer, new object[] { r, true }) as System.Collections.IEnumerable;
            if (matches == null) continue;
            var dupIds = new List<string>();
            foreach (object m in matches) {
                var mr = m as Reference;
                if (mr == null || mr.Id == r.Id) continue;
                string pairKey = String.CompareOrdinal(r.Id.ToString(), mr.Id.ToString()) < 0
                    ? (r.Id.ToString() + "|" + mr.Id.ToString())
                    : (mr.Id.ToString() + "|" + r.Id.ToString());
                if (String.IsNullOrEmpty(singleId) && !seenPairs.Add(pairKey)) continue;
                dupIds.Add(mr.Id.ToString());
            }
            if (dupIds.Count > 0) {
                var el = doc.CreateElement("duplicateGroup");
                el.SetAttribute("referenceId", r.Id.ToString());
                el.SetAttribute("duplicateIds", String.Join(",", dupIds.ToArray()));
                result.AppendChild(el);
                groupCount++;
            }
        }
        result.SetAttribute("groupCount", groupCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // --- 3. Identifier Lookup (P2-6: CTS timeout, strict mutation rejection, non-localized ReferenceType.Id) ---

    static string NormDoi(string s) {
        s = (s ?? "").Trim();
        try { s = Uri.UnescapeDataString(s); } catch { return ""; }
        s = System.Text.RegularExpressions.Regex.Replace(s, @"^(?:https?://(?:dx\.)?doi\.org/|doi\s*:\s*)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).ToLowerInvariant();
        return System.Text.RegularExpressions.Regex.IsMatch(s, @"^10\.\d{4,9}/\S+$") ? s : "";
    }

    static string NormIsbnDigits(string s) {
        return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }

    static int SafeUnsavedChangesCount(Project project) {
        try { return project.UnsavedChangesCount; } catch { return -1; }
    }

    // Kept per project: closing a project must not lock the next one.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Project, object> PendingLookups = new System.Runtime.CompilerServices.ConditionalWeakTable<Project, object>();
    internal static bool IsLookupPending(Project project) { object any; return project != null && PendingLookups.TryGetValue(project, out any); }
    internal static TimeSpan LookupTimeout = TimeSpan.FromSeconds(30);

    // An expired lookup may still be running. Writing stays locked until it has ended without changing the project.
    static async System.Threading.Tasks.Task ReleaseAfterLookup(Project project, System.Threading.Tasks.Task late, Func<bool> changed, CloudWriteSafety safety) {
        object connection = CitaviMacro.LookupConnection;
        Func<bool> release = safety == null ? delegate { return true; } : safety.HoldForPendingLookup();
        try { await late; } catch { }
        bool released = false;
        try {
            if (changed()) {
                if (safety != null) safety.LookupChangedProject();
                return;
            }
        } catch { return; } // The project was closed meanwhile. Both locks stay as they are.
        PendingLookups.Remove(project);
        try { released = release(); } catch { } // The durable lock stays and asks for a comparison.
        if (released) CitaviMacro.LookupEnded(connection);
    }

    internal static Func<Project, string, string, System.Threading.CancellationToken, System.Threading.Tasks.Task<Reference>> LookupRunnerOverride = null;

    public static async System.Threading.Tasks.Task LookupIdentifierAsync(Project project, XmlElement command, XmlElement result, CloudWriteSafety safety = null) {
        string identifier = (command.GetAttribute("identifier") ?? "").Trim();
        string idTypeName = (command.GetAttribute("identifierType") ?? "").Trim();
        if (String.IsNullOrEmpty(identifier)) throw new InvalidOperationException("identifier erforderlich.");
        // Two overlapping lookups could not tell which of them still runs or who changed the project.
        if (IsLookupPending(project)) throw new InvalidOperationException("Eine fruehere Identifikatorsuche ist noch nicht ohne Projektaenderung beendet. Bitte spaeter erneut versuchen oder das Projekt in Citavi neu oeffnen.");
        if (String.IsNullOrEmpty(idTypeName)) {
            if (identifier.StartsWith("10.", StringComparison.Ordinal) || identifier.IndexOf("doi.org/", StringComparison.OrdinalIgnoreCase) >= 0) idTypeName = "Doi";
            else if (identifier.StartsWith("PMID:", StringComparison.OrdinalIgnoreCase)) { idTypeName = "PubMedId"; identifier = identifier.Substring(5).Trim(); }
            else if (identifier.StartsWith("arXiv:", StringComparison.OrdinalIgnoreCase)) { idTypeName = "ArXivId"; identifier = identifier.Substring(6).Trim(); }
            else idTypeName = "Isbn";
        }
        bool dirtyBefore = project.IsDirty;
        int unsavedBefore = SafeUnsavedChangesCount(project);
        var refIdsBefore = new HashSet<Guid>(project.References.Select(x => x.Id));
        var personIdsBefore = new HashSet<Guid>(project.Persons.Select(x => x.Id));
        var perIdsBefore = new HashSet<Guid>(project.Periodicals.Select(x => x.Id));
        var pubIdsBefore = new HashSet<Guid>(project.Publishers.Select(x => x.Id));
        var seriesIdsBefore = new HashSet<Guid>(project.SeriesTitles.Select(x => x.Id));

        Func<bool> changed = delegate {
            return project.IsDirty != dirtyBefore ||
                SafeUnsavedChangesCount(project) != unsavedBefore ||
                !refIdsBefore.SetEquals(project.References.Select(x => x.Id)) ||
                !personIdsBefore.SetEquals(project.Persons.Select(x => x.Id)) ||
                !perIdsBefore.SetEquals(project.Periodicals.Select(x => x.Id)) ||
                !pubIdsBefore.SetEquals(project.Publishers.Select(x => x.Id)) ||
                !seriesIdsBefore.SetEquals(project.SeriesTitles.Select(x => x.Id));
        };

        Reference found = null;
        System.Threading.Tasks.Task late = null;
        try {
            using (var cts = new System.Threading.CancellationTokenSource(LookupTimeout)) {
                if (LookupRunnerOverride != null) {
                    var t = LookupRunnerOverride(project, identifier, idTypeName, cts.Token);
                    var done = await System.Threading.Tasks.Task.WhenAny(t, System.Threading.Tasks.Task.Delay(LookupTimeout));
                    if (done != t) { late = t; PendingLookups.GetOrCreateValue(project); cts.Cancel(); throw new TimeoutException("lookup-identifier Zeitlimit ueberschritten (30s)."); }
                    found = await t;
                } else {
                    var ridType = FindLoadedType("SwissAcademic.Citavi.DataExchange.ReferenceIdentifier");
                    var enumType = FindLoadedType("SwissAcademic.Citavi.DataExchange.ReferenceIdentifierType");
                    var supportType = FindLoadedType("SwissAcademic.Citavi.DataExchange.ReferenceIdentifierSupport");
                    if (ridType == null || enumType == null || supportType == null)
                        throw new InvalidOperationException("ReferenceIdentifierSupport im Citavi-SDK nicht verfuegbar.");
                    if (Char.IsDigit(idTypeName[0]) || !Enum.GetNames(enumType).Any(n => String.Equals(n, idTypeName, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("Unbekannter identifierType: " + idTypeName);
                    object parsedType = Enum.Parse(enumType, idTypeName, true);
                    object rid = Activator.CreateInstance(ridType, new object[] { identifier, parsedType });
                    object support = Activator.CreateInstance(supportType);
                    var findMethod = supportType.GetMethod("FindReferenceAsync", new[] { typeof(Project), ridType, typeof(System.Threading.CancellationToken) });
                    if (findMethod == null) throw new InvalidOperationException("FindReferenceAsync-Signatur nicht gefunden.");
                    var task = (System.Threading.Tasks.Task)findMethod.Invoke(support, new object[] { project, rid, cts.Token });
                    var done = await System.Threading.Tasks.Task.WhenAny(task, System.Threading.Tasks.Task.Delay(LookupTimeout));
                    if (done != task) { late = task; PendingLookups.GetOrCreateValue(project); cts.Cancel(); throw new TimeoutException("lookup-identifier Zeitlimit ueberschritten (30s)."); }
                    await task;
                    found = GetProp(task, "Result") as Reference;
                }
            }
        } finally {
            // P1-11: Always verify project non-mutation even on exception or timeout!
            if (changed()) {
                if (safety != null) safety.RelationOperationFailed();
                throw new InvalidOperationException("LOOKUP_MUTATED_PROJECT: FindReferenceAsync hat unerwartet Projektzustand veraendert; Abbruch.");
            }
            if (late != null) { var pending = ReleaseAfterLookup(project, late, changed, safety); }
        }
        result.SetAttribute("identifier", SafeAttr(identifier));
        result.SetAttribute("identifierType", SafeAttr(idTypeName));
        result.SetAttribute("projectMutated", "false");
        if (found == null) {
            result.SetAttribute("found", "false");
            return;
        }
        result.SetAttribute("found", "true");
        string foundDoi = NormDoi(GetStr(found, "Doi"));
        string foundIsbn = NormIsbnDigits(GetStr(found, "Isbn"));
        var dupIds = new List<string>();
        foreach (var existing in project.References) {
            if (existing.Id == found.Id) continue;
            string eDoi = NormDoi(GetStr(existing, "Doi"));
            string eIsbn = NormIsbnDigits(GetStr(existing, "Isbn"));
            if ((!String.IsNullOrEmpty(foundDoi) && foundDoi == eDoi) ||
                (!String.IsNullOrEmpty(foundIsbn) && foundIsbn.Length >= 10 && foundIsbn == eIsbn)) {
                dupIds.Add(existing.Id.ToString());
            }
        }
        result.SetAttribute("duplicateMatchIds", String.Join(",", dupIds.ToArray()));
        var doc = result.OwnerDocument;
        var rec = doc.CreateElement("candidate");
        // P2-6: Use non-localized ReferenceType.ReferenceTypeId (e.g. "JournalArticle") instead of localized ToString().
        string rtId = found.ReferenceType == null ? "" : found.ReferenceType.ReferenceTypeId.ToString();
        rec.SetAttribute("referenceType", SafeAttr(rtId));
        foreach (string f in new[] { "Title", "Subtitle", "Year", "Edition", "PageRange", "PlaceOfPublication", "Volume", "Number", "Doi", "Isbn", "OnlineAddress" }) {
            string val = GetStr(found, f);
            if (!String.IsNullOrEmpty(val)) AppendScalarChild(rec, f, val);
        }
        foreach (var a in found.Authors) {
            var ae = doc.CreateElement("author");
            ae.SetAttribute("lastName", SafeAttr(a.LastName ?? ""));
            ae.SetAttribute("firstName", SafeAttr(a.FirstName ?? ""));
            rec.AppendChild(ae);
        }
        result.AppendChild(rec);
    }

    // --- 4. RIS Export via Citavi DataExchange.Exporter (P2-10: exact RIS filter match + RequireSetProp) ---

    public static async System.Threading.Tasks.Task ExportRisAsync(Project project, XmlElement command, XmlElement result, string session, string requestId) {
        string idsAttr = (command.GetAttribute("id") ?? "").Trim();
        List<Reference> refs;
        if (String.IsNullOrEmpty(idsAttr)) {
            refs = project.References.ToList();
        } else {
            refs = new List<Reference>();
            foreach (string part in idsAttr.Split(',')) {
                if (!String.IsNullOrWhiteSpace(part)) refs.Add(FindRef(project, part.Trim()));
            }
        }
        object tm = project.Engine == null ? null : GetProp(project.Engine, "TransformerManager");
        var allTransformers = tm == null ? null : GetProp(tm, "AllTransformers") as System.Collections.IEnumerable;
        if (allTransformers == null) throw new InvalidOperationException("TransformerManager.AllTransformers nicht verfuegbar.");
        object risTransformer = null;
        foreach (object tr in allTransformers) {
            string name = (GetStr(tr, "Name") ?? "").Trim();
            string typeName = tr.GetType().Name ?? "";
            if (String.Equals(name, "RIS", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(typeName, "RISTransformer", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(typeName, "RisTransformer", StringComparison.OrdinalIgnoreCase)) {
                risTransformer = tr;
                break;
            }
        }
        if (risTransformer == null) throw new InvalidOperationException("Exakter Citavi-RIS-Exportfilter nicht gefunden.");
        var propType = FindLoadedType("SwissAcademic.Citavi.DataExchange.FileExportDataExchangeProperty");
        var exporterType = FindLoadedType("SwissAcademic.Citavi.DataExchange.Exporter");
        if (propType == null || exporterType == null) throw new InvalidOperationException("DataExchange.Exporter nicht verfuegbar.");
        string dest = Path.Combine(session, requestId + ".export.ris");
        if (File.Exists(dest)) throw new IOException("RIS-Exportdatei existiert bereits.");
        object prop = Activator.CreateInstance(propType);
        RequireSetProp(prop, "ExportReferences", refs, "FileExportDataExchangeProperty");
        RequireSetProp(prop, "FileName", dest, "FileExportDataExchangeProperty");
        RequireSetProp(prop, "Transformer", risTransformer, "FileExportDataExchangeProperty");
        RequireSetProp(prop, "ProjectName", project.Name ?? "", "FileExportDataExchangeProperty");
        object exporter = Activator.CreateInstance(exporterType);
        var runAsync = exporterType.GetMethods(InstPublic).FirstOrDefault(m => m.Name == "RunAsync" && m.GetParameters().Length == 4);
        if (runAsync == null) throw new InvalidOperationException("Exporter.RunAsync(4)-Signatur nicht gefunden.");
        byte[] bytes;
        using (var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(60)))
        using (var ms = new MemoryStream()) {
            var task = (System.Threading.Tasks.Task)runAsync.Invoke(exporter, new object[] { prop, ms, cts.Token, null });
            var done = await System.Threading.Tasks.Task.WhenAny(task, System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(60)));
            if (done != task) { cts.Cancel(); throw new TimeoutException("export-ris Zeitlimit ueberschritten (60s)."); }
            await task;
            // P2-4: Exporter.RunAsync returns Task<bool>; never publish output when Result is false!
            var tType = task.GetType();
            if (tType.IsGenericType && tType.GetGenericArguments()[0] == typeof(bool)) {
                object resObj = GetProp(task, "Result");
                if (!(resObj is bool) || !((bool)resObj))
                    throw new InvalidOperationException("Citavi RIS-Exporter meldete Fehlschlag (RunAsync=false); nichts veroeffentlicht.");
            }
            bytes = ms.ToArray();
        }
        CitaviMacro.AtomicSaveBytes(bytes, dest);
        result.SetAttribute("file", dest);
        result.SetAttribute("sha256", CitaviMacro.BytesSha256(bytes));
        result.SetAttribute("byteLength", bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        result.SetAttribute("referenceCount", refs.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // --- 5. Attachments List & Export (P1-7 safe paths/size cap, P2-7 CTS timeout + cache-pending lock) ---

    // Metadata only, scoped to this project. Never opt into linked files or fetch over the network.
    public static void PdfIndexCatalog(Project project,XmlElement result) {
        foreach(var r in project.References)foreach(var loc in r.Locations) {
            if(loc.Address==null)continue;
            var storage=ClassifyStorage(GetStr(loc.Address,"LinkedResourceType"));
            if(storage=="url"||storage=="linked")continue;
            string path=ResolveLocalAttachmentPath(project,loc,false,false);
            if(!(path??"").EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)&&
               !(loc.Address.OriginalString??"").EndsWith(".pdf",StringComparison.OrdinalIgnoreCase))continue;
            var row=result.OwnerDocument.CreateElement("pdf");
            row.SetAttribute("reference_id",r.Id.ToString());row.SetAttribute("location_id",loc.Id.ToString());
            row.SetAttribute("title",SafeAttr(r.Title??""));
            row.SetAttribute("reference_type",r.ReferenceType.ReferenceTypeId.ToString());
            if(!String.IsNullOrEmpty(path)) {
                var file=new FileInfo(path);
                if(file.Exists)row.SetAttribute("stamp",file.Length+"-"+file.LastWriteTimeUtc.Ticks+"-"+file.CreationTimeUtc.Ticks);
            }
            result.AppendChild(row);
        }
    }

    static int AppendAttachmentElements(Project project, XmlDocument doc, Reference targetRef, XmlElement parentEl, bool allowLinked, string tagName) {
        int count = 0;
        foreach (var loc in targetRef.Locations) {
            var el = doc.CreateElement(tagName);
            el.SetAttribute("locationId", loc.Id.ToString());
            el.SetAttribute("locationType", SafeAttr(loc.LocationType.ToString()));
            string rt = loc.Address == null ? "" : GetStr(loc.Address, "LinkedResourceType");
            string storage = ClassifyStorage(rt);
            string origName = loc.Address == null ? "" : GetStr(loc.Address, "OriginalString");
            string localPath = storage == "url" ? "" : ResolveLocalAttachmentPath(project, loc, allowLinked, false);
            bool cached = !String.IsNullOrEmpty(localPath) && File.Exists(localPath);
            el.SetAttribute("linkedResourceType", SafeAttr(rt));
            el.SetAttribute("storage", storage);
            el.SetAttribute("originalName", SafeAttr(storage == "url" ? origName : RedactLocalPathIfPathLike(origName)));
            string uri = loc.Address == null ? "" : (loc.Address.UriString ?? loc.Address.OriginalString ?? "");
            el.SetAttribute("uri", SafeAttr(storage == "linked" ? RedactLocalPathIfPathLike(uri) : uri));
            el.SetAttribute("cached", cached ? "true" : "false");
            if (cached) {
                try { el.SetAttribute("fileSize", new FileInfo(localPath).Length.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch { }
            }
            AppendScalarChild(el, "notes", loc.Notes ?? "");
            parentEl.AppendChild(el);
            count++;
        }
        return count;
    }

    public static void ListAttachments(Project project, XmlElement command, XmlElement result) {
        var r = FindRef(project, command.GetAttribute("id"));
        bool allowLinked = String.Equals(command.GetAttribute("allowLinked"), "true", StringComparison.Ordinal);
        result.SetAttribute("referenceId", r.Id.ToString());
        var doc = result.OwnerDocument;
        int count = AppendAttachmentElements(project, doc, r, result, allowLinked, "attachment");
        result.SetAttribute("count", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (r.ParentReference != null) {
            result.SetAttribute("parentReferenceId", r.ParentReference.Id.ToString());
            result.SetAttribute("parentTitle", SafeAttr(r.ParentReference.Title ?? ""));
            int parentCount = AppendAttachmentElements(project, doc, r.ParentReference, result, allowLinked, "parentAttachment");
            result.SetAttribute("parentCount", parentCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public static async System.Threading.Tasks.Task ExportAttachmentAsync(Project project, XmlElement command, XmlElement result, string session, string requestId, CloudWriteSafety safety = null) {
        var r = FindRef(project, command.GetAttribute("id"));
        var loc = FindLocation(r, command.GetAttribute("locationId"));
        if (loc.Address == null) throw new InvalidOperationException("Anhang hat keine Adresse.");
        string rt = GetStr(loc.Address, "LinkedResourceType");
        string storage = ClassifyStorage(rt);
        if (storage == "url") throw new InvalidOperationException("Web-URL (RemoteUri) ist kein exportierbarer Dateianhang.");
        bool allowLinked = String.Equals(command.GetAttribute("allowLinked"), "true", StringComparison.Ordinal);
        if (storage == "linked" && !allowLinked)
            throw new InvalidOperationException("Verknuepfter Dateianhang (storage=linked) erfordert explizites allowLinked=true.");
        bool triggerCache = !String.Equals(command.GetAttribute("triggerCache"), "false", StringComparison.OrdinalIgnoreCase);
        bool cacheTriggered = false;
        // P1-2 (10.1-rc6): First existence, ReparsePoint, size & read probe happens STRICTLY inside OpenSafeLocalFileRead's pinned directory chain!
        PinnedSafeFileStream pinned = TryOpenSafeLocalAttachment(project, loc, allowLinked, MaxAttachmentBytes);
        if (pinned == null && storage == "cloud" && triggerCache) {
            bool dirtyBefore = project.IsDirty;
            int unsavedBefore = SafeUnsavedChangesCount(project);
            try {
                cacheTriggered = await TriggerCloudAttachmentCacheAsync(loc.Address);
            } finally {
                // P1-11: Always check mutation or cache timeout in finally and lock CloudWriteSafety!
                bool mutated = project.IsDirty != dirtyBefore || SafeUnsavedChangesCount(project) != unsavedBefore;
                if (mutated || IsCloudCachePending) {
                    if (safety != null) safety.RelationOperationFailed();
                    if (mutated)
                        throw new InvalidOperationException("CacheAsync hat unerwartet Project.IsDirty oder UnsavedChangesCount veraendert; Export abgebrochen.");
                }
            }
            pinned = TryOpenSafeLocalAttachment(project, loc, allowLinked, MaxAttachmentBytes);
        }
        if (pinned == null)
            throw new FileNotFoundException("Anhangsdatei ist lokal oder im Cache nicht verfuegbar (storage=" + storage + ", cacheTriggered=" + cacheTriggered + ").");
        string origName = GetStr(loc.Address, "OriginalString");
        string ext = Path.GetExtension(origName);
        if (String.IsNullOrEmpty(ext) || ext.Length > 12 || ext.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ext = Path.GetExtension(pinned.FullPath);
        if (String.IsNullOrEmpty(ext) || ext.Length > 12 || ext.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ext = ".bin";
        string dest = Path.Combine(session, requestId + ".attachment" + ext);
        if (File.Exists(dest)) { pinned.Dispose(); throw new IOException("Exportierte Anhangsdatei existiert bereits."); }
        string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string sha256;
        long byteLength;
        try {
            using (pinned) {
                var src = pinned.Stream;
                using (var dst = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var sha = System.Security.Cryptography.SHA256.Create()) {
                    var buf = new byte[81920];
                    long total = 0;
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0) {
                        total += n;
                        if (total > MaxAttachmentBytes)
                            throw new InvalidOperationException("Anhangsdatei ueberschreitet beim Lesen die Obergrenze von 200 MiB.");
                        dst.Write(buf, 0, n);
                        sha.TransformBlock(buf, 0, n, null, 0);
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    dst.Flush(true);
                    sha256 = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                    byteLength = total;
                }
            }
            File.Move(tmp, dest);
        } finally {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        result.SetAttribute("referenceId", r.Id.ToString());
        result.SetAttribute("locationId", loc.Id.ToString());
        result.SetAttribute("storage", storage);
        result.SetAttribute("originalName", SafeAttr(RedactLocalPathIfPathLike(origName)));
        result.SetAttribute("cacheTriggered", cacheTriggered ? "true" : "false");
        result.SetAttribute("file", dest);
        result.SetAttribute("sha256", sha256);
        result.SetAttribute("byteLength", byteLength.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    internal static Func<object, System.Threading.Tasks.Task<bool>> CloudCacheOverride = null;

    static async System.Threading.Tasks.Task<bool> TriggerCloudAttachmentCacheAsync(object address) {
        if (CloudCacheOverride != null) return await CloudCacheOverride(address);
        var addrType = address.GetType();
        using (var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(45))) {
            foreach (string methodName in new[] { "CacheAsync", "StartCacheAsync" }) {
                // Prefer overloads accepting a CancellationToken so timeout cancels cleanly (P2-7).
                var methods = addrType.GetMethods(InstPublic)
                    .Where(m => m.Name == methodName && m.GetParameters().Length <= 2)
                    .OrderByDescending(m => m.GetParameters().Any(p => p.ParameterType == typeof(System.Threading.CancellationToken)) ? 1 : 0)
                    .ThenBy(m => m.GetParameters().Length)
                    .ToArray();
                foreach (var m in methods) {
                    var ps = m.GetParameters();
                    var args = new object[ps.Length];
                    for (int i = 0; i < ps.Length; i++) {
                        var pt = ps[i].ParameterType;
                        if (pt == typeof(System.Threading.CancellationToken)) args[i] = cts.Token;
                        else if (ps[i].HasDefaultValue) args[i] = ps[i].DefaultValue;
                        else if (pt.IsValueType) args[i] = Activator.CreateInstance(pt);
                        else {
                            try { args[i] = Activator.CreateInstance(pt); }
                            catch { args[i] = null; }
                        }
                    }
                    object ret = m.Invoke(address, args);
                    var task = ret as System.Threading.Tasks.Task;
                    if (task != null) {
                        var completed = await System.Threading.Tasks.Task.WhenAny(task, System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(45)));
                        if (completed != task) {
                            cts.Cancel();
                            cloudCacheTimeoutPending = true;
                            throw new TimeoutException("Cloud-Anhangs-Download (CacheAsync) hat Zeitlimit ueberschritten; Sitzung fuer Schreibplaene gesperrt bis Neustart.");
                        }
                        await task;
                        return true;
                    }
                    return true;
                }
            }
        }
        return false;
    }

    internal static int ParseOffset(string raw) {
        if (String.IsNullOrWhiteSpace(raw)) return 0;
        int v;
        if (!Int32.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v) || v < 0)
            throw new InvalidOperationException("Ungueltiger offset: " + raw);
        return v;
    }

    internal static int ParseLimit(string raw, int defaultValue, int max) {
        if (String.IsNullOrWhiteSpace(raw)) return defaultValue;
        int v;
        if (!Int32.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out v) || v < 1 || v > max)
            throw new InvalidOperationException("Ungueltiges limit (1 bis " + max + "): " + raw);
        return v;
    }
}
