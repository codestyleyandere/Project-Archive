using System.Text.Json.Nodes;
using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Core.Logic.Pvp;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Model.Farming;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Файлы создаются в изолированной папке. Данные установленной программы не используются.</summary>
public sealed class FarmPresetTests : IDisposable
{
    private const string Owner = "ЛичныйПерсонаж", Spec = "ЛичнаяСпециализация";
    private readonly string _home = Path.Combine(AppContext.BaseDirectory, "farms-" + Guid.NewGuid().ToString("N"));
    // Путь к одному переносимому профилю в тестовой папке.
    private string Transfer => Path.Combine(_home, "мой профиль.farm.json");
    // Путь к общей локальной библиотеке профилей.
    private string Catalog => Path.Combine(_home, "farm-profiles.json");
    private static readonly ProfessionSetup Fishing = new(Profession.Fishing, new(2, false, true, false, false));
    // Готовит исходный план нужного режима для одного владельца.
    private static PveProfile Plan(PveMode mode) => new(Owner, Spec, "Защита") { Mode = mode };
    // Открывает библиотеку в контексте занятия, персонажа и специализации.
    private FarmPresetStore Open(FarmSetup setup, string who = Owner, string specialization = Spec) =>
        new(_home, who, specialization, setup.ActivityKey());

    /// <summary>Удаляет временную библиотеку и файлы обмена.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_home)) Directory.Delete(_home, recursive: true);
    }

    // Пробуем одни и те же имя и файл для всех занятий. При добавлении режима тест проверит его тоже.
    /// <summary>Все виды фарма сохраняются отдельно, имя владельца не экспортируется.</summary>
    [Fact]
    public void AllKindsRoundTripIndependentlyAndLeaveOwnerOutOfExport()
    {
        var setups = Enum.GetValues<Profession>().Select(j => (FarmSetup)new ProfessionSetup(j, Fishing.Choice))
            .Concat(Enum.GetValues<PveMode>().Select(m => PveSetup.Capture(Plan(m))))
            .Concat(Enum.GetValues<PvpMode>().Select(m => PvpSetup.Capture(new(Owner, Spec, "Защита") { Mode = m })))
            .ToArray();
        Assert.Equal(17, setups.Select(s => s.ActivityKey()).Distinct().Count());
        foreach (var setup in setups)
        {
            var store = Open(setup);
            Assert.Empty(store.Items);
            store.SaveAs(" Первая ", setup);
            store.Rename("первая", "Моя цель");
            store.Export("Моя цель", Transfer, overwrite: true);
            string text = File.ReadAllText(Transfer);
            Assert.DoesNotContain(Owner, text);
            Assert.DoesNotContain(Spec, text);
            Assert.DoesNotContain("progress", text, StringComparison.OrdinalIgnoreCase);
            var copy = Open(setup, "Другой");
            var incoming = copy.Import(Transfer);
            Assert.Equal("Моя цель", incoming.Name);
            Assert.Equal(setup.ActivityKey(), incoming.Settings.ActivityKey());
            Assert.Equal("Моя цель (2)", copy.Import(Transfer).Name);
            Assert.Equal(2, Open(setup, "Другой").Items.Length);
            Assert.Empty(Open(setup, Owner, "Другая").Items);
            Assert.Equal("Моя цель", Assert.Single(Open(setup).Items).Name);
            copy.Delete(incoming.Name);
            Assert.Equal("Моя цель (2)", Assert.Single(Open(setup, "Другой").Items).Name);
        }
    }

    /// <summary>Загрузка меняет одну профессию и замечает параллельное редактирование.</summary>
    [Fact]
    public void ApplyReplacesOnlyOneJobAndRejectsConcurrentChanges()
    {
        var settings = new ProfileStore(_home);
        var before = settings.Current();
        var changed = settings.Change(profession: Profession.Herbalism, profile: 2, toggle: 1);
        var after = settings.Apply(before, Fishing.Job, Fishing.Choice);
        Assert.Equal(Fishing.Choice, after.Fishing);
        Assert.Equal(changed.Herbalism, after.Herbalism);
        Assert.Equal(before.Mining, after.Mining);
        Assert.Throws<InvalidDataException>(() => settings.Apply(before, Fishing.Job, new()));
        Assert.Equal(after, new ProfileStore(_home).Current());
    }

    /// <summary>Одинаковое имя не позволяет затереть соседний профиль.</summary>
    [Fact]
    public void NameConflictsNeverOverwriteAnotherPreset()
    {
        var first = Open(Fishing);
        Assert.False(File.Exists(Catalog));
        first.SaveAs("Мост", Fishing);
        first.SaveAs("Берег", Fishing);
        var other = Open(Fishing);
        first.Update("мост", Fishing with { Choice = new(1) });
        var saved = File.ReadAllBytes(Catalog);
        Assert.Throws<InvalidDataException>(() => first.SaveAs("МОСТ", Fishing));
        Assert.Throws<InvalidDataException>(() => first.Rename("Берег", " мОсТ "));
        Assert.Throws<InvalidDataException>(() => first.Rename("Мост", " \r\n"));
        Assert.Throws<InvalidDataException>(() => first.SaveAs("Новая\nстрока", Fishing));
        Assert.Throws<InvalidDataException>(() => first.SaveAs(new string('ь', 65), Fishing));
        Assert.Throws<InvalidDataException>(() => other.Delete("Мост"));
        Assert.Equal(saved, File.ReadAllBytes(Catalog));
        Assert.Equal(1, Assert.IsType<ProfessionSetup>(Open(Fishing).Items[0].Settings).Choice.Number);
    }

    /// <summary>Повторная загрузка использует знакомый маршрут, изменённый получает другое имя.</summary>
    [Fact]
    public void SameRouteIsReusedAndAnEditedPathGetsASeparateName()
    {
        var source = Plan(PveMode.ClothRoute);
        var setup = PveSetup.Capture(source);
        var sender = Open(setup);
        sender.SaveAs("Ткань для сумок", setup);
        sender.Export("Ткань для сумок", Transfer);
        var receiver = Open(setup, "Лада");
        var copy = Assert.IsType<PveSetup>(receiver.Import(Transfer).Settings);
        var saved = source.Routes;
        var target = source.WithRoutes(saved.Save(saved.Active! with { Units = 6 }, false, false)) with
        {
            Character = "Лада", Spec = "Защита", SkinRoutes = RouteBook.MaterialExample(true),
            Salvage = new() { Never = "Героический меч" }
        };
        var next = copy.Apply(target);
        Assert.Equal("Лада", next.Character);
        Assert.Equal(target.Spec, next.Spec);
        Assert.Equal(2, next.Routes.Items.Length);
        Assert.Equal(saved.Active!.Name + " (2)", next.Routes.Active!.Name);
        Assert.Equal(6, next.Routes.Items[0].Units);
        Assert.Equal(2, next.Routes.Active.Units);
        Assert.Equal(target.SkinRoutes, next.SkinRoutes);
        Assert.Equal(target.Salvage, next.Salvage);
        Assert.Equal(2, copy.Apply(next).Routes.Items.Length);
        Assert.Throws<InvalidDataException>(() => copy.Apply(Plan(PveMode.SkinRoute)));
        Assert.Throws<InvalidDataException>(() => PveSetup.Capture(source.WithRoutes(new([], -1))));
    }

    /// <summary>Охота и шкуры сохраняют соседние формы, списки вещей меняет только распыление.</summary>
    [Fact]
    public void HuntAndSkinRespectTheOtherFormsAndOnlyDisenchantChangesItemLists()
    {
        var target = Plan(PveMode.Hunt) with
        {
            Hunt = new() { SkinGoal = 68, Goal = HuntGoal.Kills, Amount = 22 },
            Salvage = new() { Allow = "Руна", Never = "Меч" }
        };
        var source = target with
        {
            Hunt = new() { SkinGoal = 81, Amount = 7, Zone = "Луга" },
            Salvage = new() { Mode = SalvageMode.Fresh, Allow = "Кольцо", Never = "Вещь" }
        };
        var hunt = PveSetup.Capture(source).Apply(target);
        Assert.Equal(68, hunt.Hunt.SkinGoal);
        Assert.Equal(7, hunt.Hunt.Amount);
        Assert.Equal(target.Salvage with { Mode = SalvageMode.Fresh }, hunt.Salvage);
        var skin = PveSetup.Capture(source with { Mode = PveMode.Skin }).Apply(target with { Mode = PveMode.Skin });
        Assert.Equal(81, skin.Hunt.SkinGoal);
        Assert.Equal(22, skin.Hunt.Amount);
        Assert.Equal("Луга", skin.Hunt.Zone);
        var filter = PveSetup.Capture(source with { Mode = PveMode.Disenchant })
            .Apply(target with { Mode = PveMode.Disenchant });
        Assert.Equal(source.Salvage, filter.Salvage);
        Assert.Equal(target.Hunt, filter.Hunt);
    }

    /// <summary>Каждый режим PvE переносит свои параметры и сохраняет личность получателя.</summary>
    [Fact]
    public void EveryPveModeUsesItsOwnSettingsAndTheRecipientKeepsTheirIdentity()
    {
        foreach (var mode in Enum.GetValues<PveMode>())
        {
            var source = Plan(mode) with
            {
                Dungeon = new() { Role = DungeonRole.Tank, Limit = 7 },
                Quest = new() { Zone = "Новая долина" }, Leveling = new() { Job = SideJob.Hunt }
            };
            var target = Plan(mode) with { Character = "Инна", Spec = "Щит", Rotation = "Одна цель" };
            var next = PveSetup.Capture(source).Apply(target);
            Assert.Equal(target.Character, next.Character);
            Assert.Equal(target.Spec, next.Spec);
            Assert.Equal(target.NeedsRotation ? source.Rotation : target.Rotation, next.Rotation);
            Assert.Equal(mode is PveMode.Dungeon or PveMode.Queue ? 7 : 2, next.Dungeon.Limit);
            Assert.Equal(mode == PveMode.Quest ? source.Quest : target.Quest, next.Quest);
            Assert.Equal(mode == PveMode.Leveling ? source.Leveling : target.Leveling, next.Leveling);
            if (target.IsRoute) Assert.Single(next.Routes.Items);
        }
    }

    /// <summary>Загрузка матча применяет только доступные для его режима поля.</summary>
    [Theory]
    [InlineData(PvpMode.Coach)]
    [InlineData(PvpMode.Series)]
    [InlineData(PvpMode.Arena)]
    public void MatchAppliesOnlyTheControlsAvailableInThisMode(PvpMode mode)
    {
        var source = new PvpProfile(Owner, Spec, "Щит")
        {
            Mode = mode, Role = PvpRole.Guard, TeamSize = 3, Map = BattleMap.Bases, Limit = 7,
            HonorGoal = 123, Example = MatchExample.Expiry, AutoAccept = true
        };
        var next = PvpSetup.Capture(source).Apply(new("Лада", "Свет", null) { Mode = mode });
        Assert.Equal("Лада", next.Character);
        Assert.Equal("Свет", next.Spec);
        Assert.Equal(source.Role, next.Role);
        Assert.Equal(mode == PvpMode.Arena ? 3 : 2, next.TeamSize);
        Assert.Equal(mode == PvpMode.Series ? 123 : 0, next.HonorGoal);
        Assert.Equal(mode != PvpMode.Coach, next.AutoAccept);
    }

    /// <summary>Чужое занятие, повреждение и новая версия оставляют оба файла целыми.</summary>
    [Fact]
    public void WrongActivityCorruptionOrUnsupportedVersionLeavesBothFilesUntouched()
    {
        var store = Open(Fishing);
        store.SaveAs("Река", Fishing);
        store.Export("Река", Transfer);
        var catalog = File.ReadAllBytes(Catalog);
        var content = File.ReadAllText(Transfer);
        var wrong = Open(new ProfessionSetup(Profession.Mining, new()));
        Assert.Throws<InvalidDataException>(() => wrong.Import(Transfer));
        Assert.Throws<InvalidDataException>(() => store.Export("Река", Catalog, true));
        Assert.Throws<IOException>(() => store.Export("Река", Transfer));
        Assert.Equal(content, File.ReadAllText(Transfer));
        void Reject(string data)
        {
            File.WriteAllText(Transfer, data);
            Assert.Throws<InvalidDataException>(() => store.Import(Transfer));
            Assert.Equal(data, File.ReadAllText(Transfer));
            Assert.Equal(catalog, File.ReadAllBytes(Catalog));
            Assert.Single(store.Items);
        }
        Reject("{?");
        Reject("null");
        Reject(new string(' ', 256 * 1024 + 1));
        var document = JsonNode.Parse(content)!;
        document["version"] = 44;
        Reject(document.ToJsonString());
        document["version"] = 1;
        var settings = document["preset"]!["settings"]!;
        Assert.Equal("profession", settings["kind"]!.GetValue<string>());
        settings["choice"]!["number"] = 8;
        Reject(document.ToJsonString());
        settings["choice"]!["number"] = 1;
        settings["other"] = 0;
        Reject(document.ToJsonString());
        settings.AsObject().Remove("other");
        settings["kind"] = "неизвестный тип";
        Reject(document.ToJsonString());
        settings.AsObject().Remove("kind");
        Reject(document.ToJsonString());
        File.WriteAllText(Catalog, "{?");
        Assert.Throws<InvalidDataException>(() => Open(Fishing));
        Assert.Equal("{?", File.ReadAllText(Catalog));
    }

    /// <summary>Переполнение и неверная конфигурация сохраняют прежнюю библиотеку.</summary>
    [Fact]
    public void FullCatalogOrInvalidSetupDoesNotReplacePreviousData()
    {
        var store = Open(Fishing);
        for (int i = 0; i < FarmPresetStore.MaxPerActivity; i++)
            store.SaveAs("Вариант " + i, Fishing);
        Assert.Throws<InvalidDataException>(() => store.SaveAs("Лишний", Fishing));
        Assert.Equal(FarmPresetStore.MaxPerActivity, Open(Fishing).Items.Length);
        var setup = PveSetup.Capture(Plan(PveMode.DungeonRoute));
        var routes = Open(setup);
        Assert.Throws<InvalidDataException>(() => routes.SaveAs("Два вида", setup with { Quest = new() }));
        Assert.Throws<InvalidDataException>(() => routes.SaveAs("Без босса", setup with { Route = Plan(PveMode.MobRoute).Routes.Active }));
        Assert.Throws<InvalidDataException>(() => routes.SaveAs("Неизвестный", setup with { Mode = (PveMode)789 }));
        Assert.Throws<InvalidDataException>(() => routes.SaveAs("Пусто", setup with { Route = null }));
        Assert.Empty(routes.Items);
    }
}
