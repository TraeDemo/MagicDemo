using System.Text.Json;
using System.Text.Json.Nodes;
using Magic.Demo.Batch;

namespace Magic.Demo.Core;

[Flags]
public enum PanelVisibility
{
    None = 0, Running = 1, DocEdit = 2, DocManage = 4, Report = 8,
    Offset = 16, Setting = 32, Account = 64, Channel = 128,
    Initial = Running | DocEdit | Setting, All = 255
}

public sealed class DemoUser
{
    public long ID { get; set; }
    public string Name { get; set; } = "";
    public string? Password { get; set; }
    public DateTime CreationTime { get; set; }
    public DateTime ExpirationTime { get; set; }
    public int Visibility { get; set; }
    public bool IsSuper { get; set; }

    private bool Flag(PanelVisibility flag) => IsSuper || ((PanelVisibility)Visibility & flag) == flag;
    public bool ShowDocEdit { get => Flag(PanelVisibility.DocEdit); set => Set(PanelVisibility.DocEdit, value); }
    public bool ShowDocManage { get => Flag(PanelVisibility.DocManage); set => Set(PanelVisibility.DocManage, value); }
    public bool ShowReport { get => Flag(PanelVisibility.Report); set => Set(PanelVisibility.Report, value); }
    public bool ShowOffset { get => Flag(PanelVisibility.Offset); set => Set(PanelVisibility.Offset, value); }
    public bool ShowSetting { get => Flag(PanelVisibility.Setting); set => Set(PanelVisibility.Setting, value); }
    public bool ShowAccount { get => Flag(PanelVisibility.Account); set => Set(PanelVisibility.Account, value); }
    private void Set(PanelVisibility flag, bool value)
    {
        if (IsSuper) return;
        Visibility = value ? Visibility | (int)flag : Visibility & ~(int)flag;
    }
}

public sealed class UserService
{
    public const string SettingPath = DemoConfigService.SettingPath;
    private readonly VirtualFileSystem vfs;
    private readonly List<DemoUser> users = [];
    private int currentIndex;
    private bool loaded;

    public UserService(VirtualFileSystem vfs)
    {
        this.vfs = vfs;
        vfs.Changed += (_, e) =>
        {
            if (saving) return;
            // Restore 会发出空 Paths 的 Reset 通知，同样需要重新读取用户与当前索引。
            if (!e.Reset && !e.Paths.Contains(SettingPath, StringComparer.OrdinalIgnoreCase)) return;
            Load();
        };
    }

    public IReadOnlyList<DemoUser> Users => users;
    public DemoUser Current => currentIndex >= 0 && currentIndex < users.Count ? users[currentIndex] : SuperUser;
    public static DemoUser SuperUser { get; } = new() { ID = -1, Name = "root", IsSuper = true, Visibility = 255, ExpirationTime = new DateTime(2100, 12, 31) };
    public bool IsSuperUser => Current.IsSuper;
    public int CurrentIndex => currentIndex;
    public event EventHandler? Changed;
    private bool saving;

    public void Initialize()
    {
        if (loaded) return;
        loaded = true;
        Load();
    }

    private void Load()
    {
        users.Clear();
        if (vfs.TryReadText(SettingPath, out var json))
        {
            try
            {
                var root = JsonNode.Parse(json) as JsonObject;
                currentIndex = root?["UserIndex"]?.GetValue<int>() ?? -1;
                if (root?["Users"] is JsonArray array)
                {
                    foreach (var node in array.OfType<JsonObject>())
                    {
                        users.Add(new DemoUser
                        {
                            ID = node["ID"]?.GetValue<long>() ?? DateTime.Now.Ticks,
                            Name = node["Name"]?.GetValue<string>() ?? "User",
                            Password = node["Password"]?.GetValue<string>(),
                            CreationTime = node["CreationTime"]?.GetValue<DateTime>() ?? DateTime.Now,
                            ExpirationTime = node["ExpirationTime"]?.GetValue<DateTime>() ?? DateTime.Today.AddYears(1),
                            Visibility = node["Visibility"]?.GetValue<int>() ?? 1
                        });
                    }
                }
            }
            catch (Exception) { /* Keep a usable local Admin if the JSON is being edited externally. */ }
        }
        if (users.Count == 0)
            users.Add(new DemoUser { ID = DateTime.Now.Ticks, Name = "Admin", ExpirationTime = new DateTime(2100, 12, 31), Visibility = 127 });
        // -1 is the original root super-user index; other negative/out-of-range values fall back to Admin.
        if (currentIndex < -1 || currentIndex >= users.Count)
        {
            currentIndex = users.FindIndex(x => x.Name == "Admin");
            if (currentIndex < 0) currentIndex = 0;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SwitchCurrent(int index)
    {
        if (index < -1 || index >= users.Count) return;
        currentIndex = index;
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Add(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || users.Any(x => x.Name == name)) return;
        users.Add(new DemoUser { ID = DateTime.Now.Ticks, Name = name.Trim(), CreationTime = DateTime.Now, ExpirationTime = DateTime.Today.AddYears(1), Visibility = (int)PanelVisibility.Initial });
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Remove(DemoUser user)
    {
        if (user.Name == "Admin") return;
        var index = users.IndexOf(user);
        if (index < 0) return;
        users.RemoveAt(index);
        if (currentIndex >= 0)
        {
            if (currentIndex > index) currentIndex--;
            else if (currentIndex == index) currentIndex = Math.Min(index, users.Count - 1);
        }
        Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Save()
    {
        if (!vfs.TryReadText(SettingPath, out var json)) return;
        try
        {
            saving = true;
            var root = JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            var array = new JsonArray();
            foreach (var user in users)
            {
                array.Add(new JsonObject
                {
                    ["ID"] = user.ID, ["Name"] = user.Name, ["Password"] = user.Password,
                    ["CreationTime"] = user.CreationTime.ToString("O"),
                    ["ExpirationTime"] = user.ExpirationTime.ToString("yyyy-MM-ddT00:00:00"),
                    ["Visibility"] = user.Visibility
                });
            }
            root["Users"] = array;
            root["UserIndex"] = currentIndex;
            vfs.WriteIfChanged(SettingPath, root.ToJsonString());
            Changed?.Invoke(this, EventArgs.Empty);
        }
        finally { saving = false; }
    }
}
