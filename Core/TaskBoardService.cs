using System.Text.Json;

namespace Magic.Demo.Core;

/// <summary>
/// Browser-local data store for the Magic task board.
/// Register this type as scoped in the application startup.
/// </summary>
public sealed class TaskBoardService
{
    public const string StorageKey = "magic.demo.taskboard.v1";
    public const string DefaultInitiator = "白延照";

    public static readonly DateTime PerpetualDate = new(9999, 12, 31);

    public static IReadOnlyList<string> Categories { get; } =
    [
        "故障问题", "功能改进", "Magic-v3", "体验优化", "其他"
    ];

    public static IReadOnlyList<string> Statuses { get; } =
    [
        "待办", "进行中", "完成", "暂停", "终止"
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly List<MagicTaskItem> items = [];
    private bool loaded;

    public IReadOnlyList<MagicTaskItem> Items => items;

    public event EventHandler? Changed;

    public async Task InitializeAsync()
    {
        if (loaded) return;
        loaded = true;
        await LoadAsync().ConfigureAwait(false);
    }

    /// <summary>Reloads the board from localStorage, falling back to the original four tasks.</summary>
    public async Task RefreshAsync()
    {
        loaded = true;
        await LoadAsync().ConfigureAwait(false);
    }

    public async Task<MagicTaskItem> AddAsync(MagicTaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        task.ID = NextId;
        task.Content = task.Content.Trim();
        task.Initiator = task.Initiator.Trim();
        items.Add(task);
        await PersistAsync().ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
        return task;
    }

    public async Task<MagicTaskItem?> UpdateAsync(MagicTaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var existing = items.FirstOrDefault(x => x.ID == task.ID);
        if (existing is null) return null;

        existing.Initiator = task.Initiator.Trim();
        existing.Category = task.Category;
        existing.CreatedAt = task.CreatedAt;
        existing.UpdatedAt = task.UpdatedAt;
        existing.Content = task.Content.Trim();
        existing.Status = task.Status;
        existing.Notes = task.Notes;

        await PersistAsync().ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
        return existing;
    }

    public async Task SaveAsync()
    {
        await PersistAsync().ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public int NextId => items.Count == 0 ? 1 : items.Max(x => x.ID) + 1;

    public MagicTaskItem CreateDraft() => new()
    {
        ID = NextId,
        Initiator = DefaultInitiator,
        Category = Categories[0],
        CreatedAt = DateTime.Today,
        UpdatedAt = PerpetualDate,
        Status = Statuses[0],
        Content = "",
        Notes = ""
    };

    private async Task LoadAsync()
    {
        List<MagicTaskItem>? loadedItems = null;
        try
        {
            var json = await JSInterop.GetLocalStorageAsync(StorageKey).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(json))
                loadedItems = JsonSerializer.Deserialize<List<MagicTaskItem>>(json, JsonOptions);
        }
        catch (JsonException)
        {
            // A damaged local value should not make the demo page unusable.
        }

        items.Clear();
        if (loadedItems is { Count: > 0 })
        {
            items.AddRange(loadedItems
                .Where(x => x is not null)
                .OrderBy(x => x.ID));
        }
        else
        {
            items.AddRange(CreateDefaultTasks());
            await PersistAsync().ConfigureAwait(false);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task PersistAsync()
    {
        var json = JsonSerializer.Serialize(items, JsonOptions);
        await JSInterop.SetLocalStorageAsync(StorageKey, json).ConfigureAwait(false);
    }

    private static IEnumerable<MagicTaskItem> CreateDefaultTasks() =>
    [
        new MagicTaskItem
        {
            ID = 8,
            Initiator = DefaultInitiator,
            Category = "Magic-v3",
            CreatedAt = new DateTime(2025, 1, 1),
            UpdatedAt = PerpetualDate,
            Content = "波形不合格颜色",
            Status = "待办"
        },
        new MagicTaskItem
        {
            ID = 19,
            Initiator = DefaultInitiator,
            Category = "功能改进",
            CreatedAt = new DateTime(2024, 11, 1),
            UpdatedAt = PerpetualDate,
            Content = "自动部署 v1.1, 动态编译",
            Status = "进行中"
        },
        new MagicTaskItem
        {
            ID = 22,
            Initiator = DefaultInitiator,
            Category = "Magic-v3",
            CreatedAt = new DateTime(2025, 1, 1),
            UpdatedAt = PerpetualDate,
            Content = "MTS风格测试列表",
            Status = "进行中"
        },
        new MagicTaskItem
        {
            ID = 25,
            Initiator = DefaultInitiator,
            Category = "功能改进",
            CreatedAt = new DateTime(2025, 1, 22),
            UpdatedAt = PerpetualDate,
            Content = "Modbus寄存器表显示设置项",
            Status = "待办"
        }
    ];
}

public sealed class MagicTaskItem
{
    public int ID { get; set; }
    public string Initiator { get; set; } = TaskBoardService.DefaultInitiator;
    public string Category { get; set; } = TaskBoardService.Categories[0];
    public DateTime CreatedAt { get; set; } = DateTime.Today;
    public DateTime UpdatedAt { get; set; } = TaskBoardService.PerpetualDate;
    public string Content { get; set; } = "";
    public string Status { get; set; } = TaskBoardService.Statuses[0];
    public string Notes { get; set; } = "";
}
