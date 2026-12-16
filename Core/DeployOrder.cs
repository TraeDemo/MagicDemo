namespace Magic.Demo.Core;

public sealed class DeployOrder
{
    public int Index { get; set; }
    public string Customer { get; set; } = "";
    public string ReviewNo { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string Commit { get; set; } = "";
    public string Version { get; set; } = "";
    public string Software { get; set; } = "Magic.v2";
    public string Format { get; set; } = "apk";
    public string PackageName { get; set; } = "";
    public string Product { get; set; } = "";
    public string Status { get; set; } = "已发布";
    public string Platform { get; set; } = "android";
}

public static class DeployOrderSeed
{
    public static List<DeployOrder> Create() =>
    [
        new() { Index = 1, Customer = "内测版", ReviewNo = "自动部署测试", UpdatedAt = new DateTime(2025,1,8,17,7,0), Commit = "0.0.3.108 Script:Date.更改有效期限", Version = "0.0.3.108", Software = "Magic.v2", Format = "apk", Product = "自动部署测试", PackageName = "Magic_v2_0.0.3.108.apk" },
        new() { Index = 2, Customer = "苏州恩都法汽车系统股份有限公司", ReviewNo = "MG-20240524-045", UpdatedAt = new DateTime(2024,6,5,15,17,0), Commit = "0.0.30.2 苏州恩都法汽车系统股份有限公司", Version = "0.0.30.2", Product = "汽车系统安规测试仪", PackageName = "Magic_0.0.30.2.apk" },
        new() { Index = 3, Customer = "宁波市红昌五金机电有限公司", ReviewNo = "MG-20240403-006", UpdatedAt = new DateTime(2024,6,11,16,44,0), Commit = "0.0.31.9 宁波市红昌五金机电有限公司-宁波拓普定子测试仪", Version = "0.0.31.9", Product = "宁波拓普定子测试仪", PackageName = "Magic_0.0.31.9.apk" },
        new() { Index = 4, Customer = "宁波市红昌五金机电有限公司", ReviewNo = "MG-20240403-006", UpdatedAt = new DateTime(2024,6,5,16,27,0), Commit = "0.0.32.1 宁波市红昌五金机电有限公司-宁波拓普定子测试仪", Version = "0.0.32.1", Product = "宁波拓普定子测试仪", PackageName = "Magic_0.0.32.1.apk" },
        new() { Index = 5, Customer = "苏州恩都法汽车系统股份有限公司", ReviewNo = "MG-20240524-045", UpdatedAt = new DateTime(2024,6,5,16,40,0), Commit = "0.0.33.1 苏州恩都法汽车系统股份有限公司", Version = "0.0.33.1", Product = "汽车系统安规测试仪", PackageName = "Magic_0.0.33.1.apk" },
        new() { Index = 6, Customer = "内测版", ReviewNo = "内测版", UpdatedAt = new DateTime(2024,6,6,15,8,0), Commit = "0.0.34.0 基于2.5.0.0 新建分支", Version = "0.0.34.0", Product = "Magic 内测版", PackageName = "Magic_0.0.34.0.apk" },
        new() { Index = 7, Customer = "内测版", ReviewNo = "内测版", UpdatedAt = new DateTime(2024,6,11,17,5,0), Commit = "0.0.35.1 宁波市红昌五金机电有限公司", Version = "0.0.35.1", Product = "Magic 内测版", PackageName = "Magic_0.0.35.1.apk" },
        new() { Index = 8, Customer = "汉宇集团股份有限公司", ReviewNo = "MG-20230824-033", UpdatedAt = new DateTime(2024,6,12,14,23,0), Commit = "0.0.36.1 汉宇集团股份有限公司", Version = "0.0.36.1", Product = "家电安规测试系统", PackageName = "Magic_0.0.36.1.apk" },
        new() { Index = 9, Customer = "希尔（上海）机器人有限公司", ReviewNo = "MG-20240511-015", UpdatedAt = new DateTime(2024,6,18,16,3,0), Commit = "0.0.37.1 希尔（上海）机器人有限公司", Version = "0.0.37.1", Product = "机器人电机测试台", PackageName = "Magic_0.0.37.1.apk" },
        new() { Index = 10, Customer = "希尔（上海）机器人有限公司", ReviewNo = "MG-20240511-015", UpdatedAt = new DateTime(2024,6,19,13,33,0), Commit = "0.0.38.2 希尔（上海）机器人有限公司", Version = "0.0.38.2", Product = "机器人电机测试台", PackageName = "Magic_0.0.38.2.apk" },
        new() { Index = 11, Customer = "华测整机", ReviewNo = "内测版", UpdatedAt = new DateTime(2024,7,25,8,14,0), Commit = "0.0.39.0 基于0.0.29.17 新建分支", Version = "0.0.39.0", Product = "华测整机测试系统", PackageName = "Magic_0.0.39.0.apk" },
        new() { Index = 12, Customer = "大连嘉源智能装备有限公司", ReviewNo = "MG-20241203-003", UpdatedAt = new DateTime(2024,12,19,20,30,0), Commit = "2.10.1.0 基于2.10.0.0 新建分支", Version = "2.10.1.0", Software = "Magic.v2", Format = "apk", Product = "定子测试设备", PackageName = "Magic.v2_2.10.1.0.apk" },
        new() { Index = 13, Customer = "库卡柔性系统（上海）有限公司", ReviewNo = "MG-20241211-019", UpdatedAt = new DateTime(2024,12,19,20,30,0), Commit = "2.10.10.0 基于2.10.0.0 新建分支", Version = "2.10.10.0", Product = "柔性测试系统", PackageName = "Magic.v2_2.10.10.0.apk" },
        new() { Index = 14, Customer = "上海纽脉医疗科技股份有限公司", ReviewNo = "MG-20241211-020", UpdatedAt = new DateTime(2024,12,19,20,30,0), Commit = "2.10.11.0 基于2.10.0.0 新建分支", Version = "2.10.11.0", Product = "医疗电气安全测试", PackageName = "Magic.v2_2.10.11.0.apk" },
        new() { Index = 15, Customer = "厦门豪天科技有限公司", ReviewNo = "MG-20241212-021", UpdatedAt = new DateTime(2024,12,19,20,30,0), Commit = "2.10.12.0 基于2.10.0.0 新建分支", Version = "2.10.12.0", Product = "电机综合测试", PackageName = "Magic.v2_2.10.12.0.apk" },
        new() { Index = 16, Customer = "巨力自动化设备（浙江）有限公司", ReviewNo = "MG-20241213-022", UpdatedAt = new DateTime(2025,1,2,14,54,0), Commit = "2.10.13.1 Feat:增加设置温度参数", Version = "2.10.13.1", Product = "温度与安规测试", PackageName = "Magic.v2_2.10.13.1.apk" }
    ];
}
