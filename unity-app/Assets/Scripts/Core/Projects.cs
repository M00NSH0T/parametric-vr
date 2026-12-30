using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ParametricVR.Interaction;
using ParametricVR.Net;
using ParametricVR.Parametric;
using UnityEngine;
using UnityEngine.Networking;

namespace ParametricVR.Core
{
    [Serializable] public class ChatTurn { public string role, content; }

    /// <summary>The Ask AI conversation saved inside a project: its questions and replies, which engine answered, and
    /// the Claude Code session so a follow-up on the same PC resumes with everything it did.</summary>
    [Serializable] public class ChatSnapshot
    {
        public string conversation_id = "", engine = "", claude_session = "";
        public List<ChatTurn> turns = new List<ChatTurn>();
        public int Exchanges => (turns?.Count ?? 0) / 2;
    }

    /// <summary>
    /// Named projects (owner, 2026-12-14: "The Save button needs to let me save projects with filenames, etc. One save
    /// button with a load that just loads the default project is not going to work"; and the AI chat should be saved
    /// with the project so it can be referred to next time). A project is one file in persistentDataPath/projects:
    /// the whole workspace plus the Ask AI chat. Save writes the open project (the first Save asks for a name), Save as
    /// writes a copy under a new name, Open lists projects newest first, New starts an empty workspace and a new chat.
    /// Opening and New are undoable like any other workspace change. The older single workspace.json, if there is
    /// one, is listed as "Old workspace" so nothing saved before is lost.
    /// </summary>
    public static class Projects
    {
        public const string Extension = ".pvr.json";
        const string CurrentKey = "ParametricVR.CurrentProject";
        public static string Folder => Path.Combine(Application.persistentDataPath, "projects");
        public static string LegacyPath => Path.Combine(Application.persistentDataPath, "workspace.json");
        /// <summary>Supplied by the Ask AI panel: its conversation to save, and how to put a saved one back.</summary>
        public static Func<ChatSnapshot> CaptureChat;
        public static Action<ChatSnapshot> RestoreChat;
        public static event Action Changed;

        public struct Entry { public string name, path, location; public DateTime time; public int parts, exchanges; public bool legacy; }
        [Serializable] class Info { public int parts, exchanges; }

        // Owner, Quest 2026-12-14: Save in a fresh session overwrote the dragonfly project ("I did not create a new project,
        // it was just the initial blank one. If I select save on a new project, it should behave just as if i'd selected
        // save as, just like what happens in MS Word"). The open project used to be remembered across launches while the
        // workspace started blank, so Save wrote the blank session over the last project. It is now this run's only: a
        // fresh launch is untitled and Save asks for a name. The last project's name is kept only to reopen it.
        static string _current = "";
        /// <summary>The project open in this run ("" = untitled: Save asks for a name).</summary>
        public static string Current
        {
            get => _current;
            private set { _current = value ?? ""; if (_current.Length > 0) { PlayerPrefs.SetString(CurrentKey, _current); PlayerPrefs.Save(); } Changed?.Invoke(); }
        }
        /// <summary>The project last open in an earlier run (for "load workspace" / the AI's load).</summary>
        public static string Last => PlayerPrefs.GetString(CurrentKey, "");
        /// <summary>The workspace is no longer tied to a saved project (the next Save asks for a name); the parts stay.</summary>
        public static void Forget() => Current = "";

        /// <summary>A name that is safe as a file name: letters, digits, spaces and - _ ( ) . kept, at most 48 characters.</summary>
        public static string Clean(string name)
        {
            var kept = new string((name ?? "").Where(c => char.IsLetterOrDigit(c) || " -_().".IndexOf(c) >= 0).ToArray());
            kept = string.Join(" ", kept.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Trim('.', ' ');
            return kept.Length > 48 ? kept.Substring(0, 48).Trim() : kept;
        }
        public static string PathFor(string name) => Path.Combine(Folder, Clean(name) + Extension);
        static string InfoPath(string path) => path.Substring(0, path.Length - Extension.Length) + ".pvr.info";

        /// <summary>Saves the open project; with none open yet it asks for a name first.</summary>
        public static void Save()
        {
            var current = Current;
            if (string.IsNullOrEmpty(current) || !File.Exists(PathFor(current))) { SaveAsPrompt(); return; }
            Write(current, "Saved");
        }
        /// <summary>Saves without asking (the AI's save, and voice): the open project, or a dated new one.</summary>
        public static void SaveQuietly()
        {
            var current = Current;
            Write(string.IsNullOrEmpty(current) ? "Project " + DateTime.Now.ToString("yyyy-MM-dd HHmm") : current, "Saved");
        }
        public static void SaveAsPrompt()
        {
            var current = Current;
            ParametricVR.UI.SpatialKeyboard.Open("Project name", string.IsNullOrEmpty(current) ? "" : current + " copy",
                name => { if (!string.IsNullOrWhiteSpace(name)) SaveAs(name); });
        }
        /// <summary>Saves under a new name and makes it the open project. A name already used by another project gets a
        /// number added rather than overwriting it.</summary>
        public static bool SaveAs(string name)
        {
            var clean = Clean(name);
            if (clean.Length == 0) { AppStatus.Set("Give the project a name with letters or digits"); return false; }
            var unique = clean;
            for (int n = 2; File.Exists(PathFor(unique)) && unique != Current; n++) unique = clean + " " + n;
            return Write(unique, "Saved as");
        }

        static bool Write(string name, string verb)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                var snapshot = WorkspaceState.Capture();
                snapshot.project = name;
                snapshot.chat = CaptureChat?.Invoke() ?? new ChatSnapshot();
                var path = PathFor(name);
                var json = JsonUtility.ToJson(snapshot);
                // Never lose a saved project to an overwrite: the copy being replaced joins that project's versions.
                if (File.Exists(path) && File.ReadAllText(path) != json) Versions.Keep(name, path, "before save " + DateTime.Now.ToString("HHmm"));
                File.WriteAllText(path + ".tmp", json);
                File.Copy(path + ".tmp", path, true); File.Delete(path + ".tmp");
                File.WriteAllText(InfoPath(path), JsonUtility.ToJson(new Info { parts = snapshot.models.Length, exchanges = snapshot.chat.Exchanges }));
                Current = name;
                AppStatus.Set(verb + " “" + name + "” · " + snapshot.models.Length + " part" + (snapshot.models.Length == 1 ? "" : "s") +
                              (snapshot.chat.Exchanges > 0 ? " · AI chat (" + snapshot.chat.Exchanges + ")" : "") +
                              (Location == Headset ? "" : " · copying to " + LocationLabel + "…"));
                if (Location != Headset) Run(Upload(Location, name, File.ReadAllBytes(path)));
                return true;
            }
            catch (Exception e) { AppStatus.Set("Save failed: " + e.Message); return false; }
        }

        /// <summary>Saved projects, newest first, then the older single workspace file if there is one.</summary>
        public static List<Entry> List()
        {
            var list = new List<Entry>();
            if (Directory.Exists(Folder))
                foreach (var path in Directory.GetFiles(Folder, "*" + Extension))
                {
                    var entry = new Entry { path = path, name = Path.GetFileName(path).Substring(0, Path.GetFileName(path).Length - Extension.Length), time = File.GetLastWriteTime(path) };
                    try { if (File.Exists(InfoPath(path))) { var info = JsonUtility.FromJson<Info>(File.ReadAllText(InfoPath(path))); entry.parts = info.parts; entry.exchanges = info.exchanges; } }
                    catch (Exception) { }
                    list.Add(entry);
                }
            list.Sort((a, b) => b.time.CompareTo(a.time));
            if (File.Exists(LegacyPath)) list.Add(new Entry { path = LegacyPath, name = "Old workspace", time = File.GetLastWriteTime(LegacyPath), legacy = true });
            return list;
        }

        /// <summary>Opens a saved project: its parts replace the workspace (undoable) and its AI chat becomes the current one.</summary>
        public static bool Open(string path)
        {
            try
            {
                var snapshot = JsonUtility.FromJson<WorkspaceSnapshot>(File.ReadAllText(path));
                WorkspaceHistory.Record(); WorkspaceHistory.Restoring = true;
                WorkspaceState.Restore(snapshot);
                bool legacy = Path.GetFullPath(path) == Path.GetFullPath(LegacyPath);
                var name = legacy ? "" : Path.GetFileName(path).Substring(0, Path.GetFileName(path).Length - Extension.Length);
                Current = name;
                var chat = snapshot.chat ?? new ChatSnapshot();
                RestoreChat?.Invoke(chat);
                AppStatus.Set((legacy ? "Opened the old workspace" : "Opened “" + name + "”") + " · " + snapshot.models.Length + " parts" +
                              (chat.Exchanges > 0 ? " · AI chat restored (" + chat.Exchanges + ")" : ""));
                return true;
            }
            catch (Exception e) { AppStatus.Set("Open failed: " + e.Message); return false; }
            finally { WorkspaceHistory.Restoring = false; }
        }
        /// <summary>Reopens the open project from its file (the AI's "load"); without one, the old workspace file.</summary>
        public static bool Reopen()
        {
            var current = string.IsNullOrEmpty(Current) ? Last : Current;
            if (!string.IsNullOrEmpty(current) && File.Exists(PathFor(current))) return Open(PathFor(current));
            if (File.Exists(LegacyPath)) return Open(LegacyPath);
            AppStatus.Set("No saved project to open"); return false;
        }
        /// <summary>An empty workspace and a new AI chat (undoable); the next Save asks for a name.</summary>
        public static void New()
        {
            WorkspaceHistory.Record(); WorkspaceHistory.Restoring = true;
            try { WorkspaceState.Restore(new WorkspaceSnapshot { models = new ModelSnapshot[0] }); }
            finally { WorkspaceHistory.Restoring = false; }
            Current = "";
            RestoreChat?.Invoke(new ChatSnapshot());
            AppStatus.Set("New project · Save asks for a name");
        }

        // ------------------------------------------------------------ where projects are kept (owner, 2026-12-14)
        // "I'd like to be able to save all this to Google Drive, ideally, by logging in. Or pick a network location on my
        // LAN." Every project is saved on the headset; with a PC location chosen (This PC, OneDrive or Google Drive for
        // desktop folders the PC finds, or a LAN folder added here) Save also copies it there, and the Projects page lists
        // and opens the projects kept there. The PC's backend does the writing (backend/app/storage.py).
        public const string Headset = "headset";
        const string LocationKey = "ParametricVR.ProjectLocation";
        [Serializable] public class StorageLocation { public string id, label, kind, folder; public bool available; }
        [Serializable] class StorageLocationList { public StorageLocation[] locations; }
        [Serializable] class RemoteProject { public string name, modified; public int parts, exchanges; }
        [Serializable] class RemoteProjectList { public RemoteProject[] projects; public string folder; }
        public static readonly List<StorageLocation> Locations = new List<StorageLocation>();
        /// <summary>The projects at the chosen PC location, once fetched; null while loading or for the headset.</summary>
        public static List<Entry> RemoteEntries { get; private set; }
        public static string RemoteFolder { get; private set; } = "";
        public static string RemoteError { get; private set; } = "";
        public static string Location
        {
            get => PlayerPrefs.GetString(LocationKey, Headset);
            set { PlayerPrefs.SetString(LocationKey, string.IsNullOrEmpty(value) ? Headset : value); PlayerPrefs.Save(); RemoteEntries = null; Changed?.Invoke(); }
        }
        public static string LocationLabel => Location == Headset ? "Headset" : Locations.FirstOrDefault(l => l.id == Location)?.label ?? "PC";
        static string Url(string path) => (BackendClient.Instance != null ? BackendClient.Instance.baseUrl : "") + path;
        static void Run(IEnumerator routine) { if (BackendClient.Instance != null) BackendClient.Instance.StartCoroutine(routine); }

        /// <summary>Fetches the PC's locations and, for a PC location, its project list; then calls <paramref name="done"/>.</summary>
        public static void Refresh(Action done) => Run(RefreshRoutine(done));
        public static IEnumerator RefreshRoutine(Action done)
        {
            RemoteError = "";
            using (var req = UnityWebRequest.Get(Url("/storage/locations")))
            {
                req.timeout = 15; yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    Locations.Clear();
                    Locations.AddRange(JsonUtility.FromJson<StorageLocationList>(req.downloadHandler.text)?.locations ?? new StorageLocation[0]);
                }
                else RemoteError = "PC not reachable: " + BackendClient.ErrorText(req);
            }
            if (Location != Headset && RemoteError == "")
            {
                using var req = UnityWebRequest.Get(Url("/storage/" + UnityWebRequest.EscapeURL(Location) + "/projects"));
                req.timeout = 20; yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    var list = JsonUtility.FromJson<RemoteProjectList>(req.downloadHandler.text);
                    RemoteFolder = list?.folder ?? "";
                    RemoteEntries = (list?.projects ?? new RemoteProject[0]).Select(p => new Entry
                    {
                        name = p.name, location = Location, parts = p.parts, exchanges = p.exchanges,
                        time = DateTime.TryParse(p.modified, out var t) ? t : DateTime.MinValue
                    }).ToList();
                }
                else { RemoteError = LocationLabel + ": " + BackendClient.ErrorText(req); RemoteEntries = new List<Entry>(); }
            }
            done?.Invoke();
        }
        /// <summary>The Location tile: Headset, then each location the PC can reach, round again.</summary>
        public static void NextLocation(Action done)
        {
            var ids = new List<string> { Headset };
            ids.AddRange(Locations.Where(l => l.available).Select(l => l.id));
            int at = ids.IndexOf(Location);
            Location = ids[(at + 1) % ids.Count];
            AppStatus.Set("Projects kept on " + LocationLabel + (Location == Headset ? "" : " (and on the headset)"));
            Refresh(done);
        }
        /// <summary>Adds a folder the PC can reach (a LAN share such as //nas/share/cad, or a mapped drive) and uses it.</summary>
        public static void AddFolderPrompt(Action done)
        {
            ParametricVR.UI.SpatialKeyboard.Open("Folder the PC can reach, e.g. //nas/share/cad", "//", path =>
            {
                if (string.IsNullOrWhiteSpace(path) || path.Trim() == "//") return;
                Run(AddFolder(path.Trim(), done));
            });
        }
        static IEnumerator AddFolder(string path, Action done)
        {
            var body = "{\"path\":\"" + path.Replace("\\", "\\\\").Replace("\"", "") + "\"}";
            using var req = new UnityWebRequest(Url("/storage/locations"), "POST")
            { uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" }, downloadHandler = new DownloadHandlerBuffer(), timeout = 30 };
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { AppStatus.Set("Folder not added: " + BackendClient.ErrorText(req)); done?.Invoke(); yield break; }
            var added = JsonUtility.FromJson<StorageLocation>(req.downloadHandler.text);
            Locations.RemoveAll(l => l.id == added.id); Locations.Add(added);
            Location = added.id;
            AppStatus.Set("Projects now kept in " + added.label + " (" + added.folder + ") and on the headset");
            yield return RefreshRoutine(done);
        }
        static IEnumerator Upload(string location, string name, byte[] bytes)
        {
            string label = Locations.FirstOrDefault(l => l.id == location)?.label ?? location;
            using var req = new UnityWebRequest(Url("/storage/" + UnityWebRequest.EscapeURL(location) + "/projects/" + UnityWebRequest.EscapeURL(name).Replace("+", "%20")), "PUT")
            { uploadHandler = new UploadHandlerRaw(bytes) { contentType = "application/json" }, downloadHandler = new DownloadHandlerBuffer(), timeout = 120 };
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { AppStatus.Set("“" + name + "” saved on the headset; " + label + " copy failed: " + BackendClient.ErrorText(req)); yield break; }
            AppStatus.Set("Saved “" + name + "” to " + label + " and the headset");
            RemoteEntries = null;
        }
        /// <summary>Reads a project's file: from the headset, or downloaded from its PC location.</summary>
        public static IEnumerator Read(Entry entry, Action<string> got)
        {
            if (string.IsNullOrEmpty(entry.location)) { string text = null; try { text = File.ReadAllText(entry.path); } catch (Exception e) { AppStatus.Set("Could not read “" + entry.name + "”: " + e.Message); } got(text); yield break; }
            using var req = UnityWebRequest.Get(Url("/storage/" + UnityWebRequest.EscapeURL(entry.location) + "/projects/" + UnityWebRequest.EscapeURL(entry.name).Replace("+", "%20")));
            req.timeout = 120; yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success) { AppStatus.Set("Could not fetch “" + entry.name + "”: " + BackendClient.ErrorText(req)); got(null); yield break; }
            got(req.downloadHandler.text);
        }
        /// <summary>Opens a project kept at a PC location: its file replaces the headset copy of the same name (the older
        /// headset copy is kept among that project's versions first), then opens like any project.</summary>
        public static void OpenEntry(Entry entry, Action done)
        {
            if (string.IsNullOrEmpty(entry.location)) { Open(entry.path); done?.Invoke(); return; }
            Run(Read(entry, text =>
            {
                if (text == null) { done?.Invoke(); return; }
                try
                {
                    Directory.CreateDirectory(Folder); var path = PathFor(entry.name);
                    if (File.Exists(path) && File.ReadAllText(path) != text) Versions.Keep(entry.name, path, "headset copy before opening from " + LocationLabel);
                    File.WriteAllText(path + ".tmp", text); File.Copy(path + ".tmp", path, true); File.Delete(path + ".tmp");
                    var snapshot = JsonUtility.FromJson<WorkspaceSnapshot>(text);
                    File.WriteAllText(InfoPath(path), JsonUtility.ToJson(new Info { parts = snapshot?.models?.Length ?? 0, exchanges = snapshot?.chat?.Exchanges ?? 0 }));
                    Open(path);
                }
                catch (Exception e) { AppStatus.Set("Open failed: " + e.Message); }
                done?.Invoke();
            }));
        }
        /// <summary>Owner, 2026-12-14: "I should be able to also import in parts from other projects". Adds every part of
        /// another project (with its joints, gear pairs and groups) to the open workspace, as new parts placed in front of
        /// you; the open project, its chat and its name stay. Undoable.</summary>
        public static void ImportEntry(Entry entry, Action done)
        {
            Run(Read(entry, text =>
            {
                if (text != null)
                {
                    try { ImportParts(JsonUtility.FromJson<WorkspaceSnapshot>(text), entry.name); }
                    catch (Exception e) { AppStatus.Set("Import failed: " + e.Message); }
                }
                done?.Invoke();
            }));
        }
        public static int ImportParts(WorkspaceSnapshot snapshot, string from)
        {
            if (snapshot?.models == null || snapshot.models.Length == 0) { AppStatus.Set("“" + from + "” has no parts to import"); return 0; }
            WorkspaceState.Validate(snapshot);
            if (AssemblySystem.IsSimulating) AssemblySystem.StopSimulation();
            WorkspaceHistory.Record();
            var ids = snapshot.models.ToDictionary(m => m.id, m => Guid.NewGuid().ToString("N"));
            var groups = new Dictionary<string, string>();
            var centre = Vector3.zero; foreach (var m in snapshot.models) centre += m.position; centre /= snapshot.models.Length;
            var target = WorkspaceState.Models != null ? WorkspaceState.Models.InverseTransformPoint(WorkspaceState.SpawnPoint()) : WorkspaceState.SpawnPoint();
            ParametricModel first = null;
            foreach (var source in snapshot.models)
            {
                var copy = JsonUtility.FromJson<ModelSnapshot>(JsonUtility.ToJson(source));
                copy.id = ids[source.id]; copy.position = source.position - centre + target;
                if (!string.IsNullOrEmpty(source.group)) { if (!groups.TryGetValue(source.group, out var g)) groups[source.group] = g = Guid.NewGuid().ToString("N"); copy.group = g; }
                var made = ParametricModel.Restore(copy); if (first == null) first = made;
            }
            MateData Remap(MateData m) { var c = JsonUtility.FromJson<MateData>(JsonUtility.ToJson(m)); c.a = ids[m.a]; c.b = ids[m.b]; return c; }
            AssemblySystem.Restore(AssemblySystem.Capture().Concat((snapshot.mates ?? new MateData[0]).Select(Remap)).ToArray());
            RobotDrives.Restore(RobotDrives.Capture().Concat((snapshot.gears ?? new GearData[0]).Select(g => new GearData { a = ids[g.a], b = ids[g.b], ratio = g.ratio, max_torque = g.max_torque })).ToArray());
            first?.Select();
            int n = snapshot.models.Length;
            AppStatus.Set("Imported " + n + " part" + (n == 1 ? "" : "s") + " from “" + from + "” · in front of you · X undoes");
            return n;
        }
    }
}
