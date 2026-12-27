using Microsoft.Win32;

namespace Sirus.Desktop;

internal sealed partial class Dashboard
{
    private Specialization Profile => _library.Profile;
    private Rotation? Active => Profile.Active;
    private string _saveStatus = "";

    private void SaveProfile(Specialization profile, string message = "Ротация сохранена") =>
        SaveLibrary(_library.Update(profile), message);

    private void SaveLibrary(Library next, string message)
    {
        _rotations.Save(next);
        PveLibraryChanged(next.Profile);
        _library = next;
        if (_character.Name != Profile.Character)
            _character = _profiles.Change(Profile.Character);
        _saveStatus = message;
        Draw();
    }

    private void ChangeRotation(Rotation rotation) => SaveProfile(Profile.Update(rotation));

    private FrameworkElement RotationPage()
    {
        var list = Stack();
        _priorityRows = list;
        if (Active is { Rules.Length: > 0 } rotation)
        {
            for (int i = 0; i < rotation.Rules.Length; i++)
            {
                if (i > 0)
                    list.Children.Add(Divider().Space(12, right: 12));
                list.Children.Add(RuleLine(rotation, i));
            }
        }
        else
        {
            string tip = Active == null ? "Создайте ротацию или импортируйте её из файла."
                : "Добавьте первую способность и задайте условия её выбора.";
            list.Children.Add(Txt(tip, Muted, wrap: true).Space(14, 18, 14, 18));
        }

        var add = Btn("Добавить способность", () => EditRule(Active!.Rules.Length), Icon.Add, "Primary",
            small: true).Id("rule.add");
        var test = Btn("Проверить", () => Navigate(Section.Simulator), Icon.Trial, small: true).Id("rotation.check");
        test.IsEnabled = Active != null;
        add.IsEnabled = Active != null;
        var priority = PanelBox(Icon.Rotation, "Правила по приоритету", list, Inline(test.Space(right: 8), add));
        var note = Txt("Перетаскивайте строки за точки слева или используйте стрелки.", Muted, 13, wrap: true);
        var status = Txt(_saveStatus, Green, 13).Id("rotation.status");
        int count = 0;
        var warnings = Active == null ? null : Diagnostics(Active, out count);
        var page = Stack(ProfilePanel(warnings, count), priority.Space(top: 14),
            Row((-1, note), (0, status.Space(left: 8))).Space(2, 9, 2));
        if (warnings != null)
            page.Children.Add(warnings.Space(top: 12));
        return page;
    }

    private FrameworkElement ProfilePanel(Border? warnings, int count)
    {
        var people = Choice(_library.Profiles.Select(p => p.Character + " · " + p.Spec), _library.Current,
            index => Protect(() => SaveLibrary(_library with { Current = index }, "Профиль выбран")))
            .Id("rotation.profile", "Персонаж и специализация");
        var createProfile = Btn("Новый профиль", NewProfile, Icon.Add, small: true).Id("profile.new");
        var export = Btn("Экспорт", () => Protect(Export), Icon.Export, "Flat", Blue, true).Id("rotation.export");
        export.IsEnabled = Active != null;
        var import = Btn("Импорт", () => Protect(Import), Icon.Import, "Flat", Blue, true).Id("rotation.import");
        var names = Choice(Profile.Rotations.Select(x => x.Name), Profile.Selected,
            index => Protect(() => SaveProfile(Profile with { Selected = index }, "Ротация выбрана")))
            .Id("rotation.selected", "Выбранная ротация");
        names.IsEnabled = Active != null;
        var create = Btn("Создать", () => NameRotation(false, false), Icon.Add, small: true).Id("rotation.new");
        var rename = Btn("Переименовать", () => NameRotation(false, true), Icon.Edit, small: true).Id("rotation.rename");
        var copy = Btn("Копия", () => NameRotation(true, false), Icon.Copy, small: true).Id("rotation.copy");
        var delete = Tool("Удалить ротацию", Icon.Delete, DeleteRotation, Red).Id("rotation.delete");
        rename.IsEnabled = copy.IsEnabled = delete.IsEnabled = Active != null;
        var group = Inline(create, copy.Space(left: 6), rename.Space(left: 6), delete.Space(left: 4));
        var selector = Row((94, Txt("Ротация", Muted)), (-1, names));
        var fields = Stack(Row((94, Txt("Профиль", Muted)), (-1, people), (0, createProfile.Space(left: 8))),
            (_narrow ? (FrameworkElement)Stack(selector, group.Space(94, 7)) :
                Row((-1, selector), (0, group.Space(left: 8)))).Space(top: 9)).Space(14, 12, 14, 12);
        var tools = Inline(import, export.Space(left: 3));
        if (warnings != null)
            tools.Children.Insert(0, WarningLink(warnings, count).Space(right: 4));
        return PanelBox(Icon.Person, "Персонаж и специализация", fields, tools);
    }

    private void NewProfile()
    {
        var name = Input(Profile.Character).Id("profile.character");
        var spec = Input("").Id("profile.spec");
        var form = Stack(Field("Персонаж", name), Field("Специализация", spec).Space(top: 12),
            Txt("Можно ввести любую специализацию. Для существующей пары откроется её список ротаций.",
                Muted, 13, wrap: true).Space(top: 12));
        var dialog = new EditDialog(Host, "Профиль", form, () =>
            SaveLibrary(_library.Open(name.Text, spec.Text), "Профиль выбран"), "Открыть");
        dialog.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        dialog.ShowDialog();
    }

    private void NameRotation(bool copy, bool rename)
    {
        string title = rename ? "Переименовать ротацию" : copy ? "Копировать ротацию" : "Новая ротация";
        var original = Active;
        string initial = rename ? original!.Name : copy ? Profile.FreeName(original!.Name) : "";
        EditDialog.NameDialog(Host, title, initial, name =>
        {
            var next = rename ? Profile.Update(original! with { Name = name })
                : Profile.Add(copy ? original! with { Name = name } : new Rotation(name, []));
            SaveProfile(next);
        }, rename ? "Сохранить" : copy ? "Копировать" : "Создать");
    }

    private void DeleteRotation()
    {
        var prompt = Txt($"Удалить ротацию «{Active!.Name}» со всеми правилами? Другие ротации останутся без изменений.",
            wrap: true);
        new EditDialog(Host, "Удаление ротации", prompt,
            () => SaveProfile(Profile.Delete(), "Ротация удалена"), "Удалить").ShowDialog();
    }

    private void Import()
    {
        var open = new OpenFileDialog
        {
            Title = "Импорт ротации", Filter = "Ротации Sirus (*.json)|*.json",
            InitialDirectory = _rotations.PrepareExchangeDirectory(), RestoreDirectory = true
        };
        if (open.ShowDialog(Host) != true)
            return;
        var rotation = RotationStore.Import(open.FileName);
        EditDialog.NameDialog(Host, "Импорт ротации", Profile.FreeName(rotation.Name), name =>
            SaveProfile(Profile.Add(rotation with { Name = name }), "Ротация импортирована"), "Импортировать");
    }

    private void Export()
    {
        var save = new SaveFileDialog
        {
            Title = "Экспорт ротации", DefaultExt = ".json", AddExtension = true,
            InitialDirectory = _rotations.PrepareExchangeDirectory(), RestoreDirectory = true,
            Filter = "Ротации Sirus (*.json)|*.json", OverwritePrompt = true,
            FileName = RotationStore.FileNameFor(Active!)
        };
        if (save.ShowDialog(Host) != true)
            return;
        if (string.Equals(Path.GetFullPath(save.FileName), Path.GetFullPath(Path.Combine(_professionDirectory, "profiles.json")),
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Выберите файл вне настроек профессий.");
        if (string.Equals(Path.GetFullPath(save.FileName), _pveStore.FilePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Выберите файл вне настроек PvE.");
        _rotations.Export(save.FileName, Active!, overwrite: true);
        _saveStatus = "Ротация экспортирована";
        DrawBody();
    }

    private void EditRule(int index)
    {
        var rotation = Active!;
        Rule? before = index < rotation.Rules.Length ? rotation.Rules[index] : null;
        var editor = new RuleEditor(before);
        var title = before == null ? "Добавить способность" : "Изменить правило";
        var dialog = new EditDialog(Host, title, editor,
            () => ChangeRotation(rotation.Set(index, editor.Read())), width: Math.Min(800, Host.ActualWidth));
        if (dialog.ShowDialog() == true && before == null)
            _body.ScrollToBottom();
    }

    private void DeleteRule(int index)
    {
        var rotation = Active!;
        var text = Txt($"Удалить правило №{index + 1} «{rotation.Rules[index].Ability}»?", wrap: true);
        new EditDialog(Host, "Удаление правила", text, () => ChangeRotation(rotation.Remove(index)), "Удалить").ShowDialog();
    }
}
