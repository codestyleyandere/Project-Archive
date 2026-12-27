namespace Sirus.Desktop;

internal sealed class RuleEditor : StackPanel
{
    private readonly TextBox _ability;
    private readonly TextBox _key;
    private readonly ComboBox _aim;
    private readonly CheckBox _enabled;
    private readonly GroupEditor _group;
    private readonly ToolTip _hint = new() { Content = "Нажмите сочетание клавиш. Esc отменит запись." };

    public RuleEditor(Rule? rule)
    {
        _ability = Input(rule?.Ability ?? "").Id("rule.ability");
        _key = Input(rule?.Key ?? "", 32).Id("rule.key");
        _key.ToolTip = "Введите сочетание вручную или нажмите кнопку записи справа";
        _aim = Choice(Enum.GetValues<Aim>().Select(x => x.Label()), (int)(rule?.Aim ?? Aim.Enemy)).Id("rule.aim");
        _enabled = Check("Правило включено", rule?.Enabled ?? true).Id("rule.enabled");
        _group = new GroupEditor(rule?.When ?? Group.All(), 0, null);

        var capture = Btn("Записать", () =>
        {
            _key.IsReadOnly = true;
            _key.Background = Paint(Chosen);
            _key.SelectAll();
            _key.Focus();
            _hint.PlacementTarget = _key;
            _hint.IsOpen = true;
        }, Icon.Key, small: true).Id("rule.capture");
        _key.PreviewKeyDown += Capture;
        _key.LostKeyboardFocus += (_, _) => EndCapture();
        var hotkey = Row((-1, _key), (0, capture.Space(left: 6)));
        var controls = Row((-1, Field("Способность", _ability).Space(right: 10)),
            (212, Field("Клавиша", hotkey).Space(right: 10)), (152, Field("Цель", _aim)));
        Children.Add(PanelBox(Icon.Rotation, "Действие", controls.Space(14, 12, 14, 14), _enabled));
        Children.Add(Row((-1, Txt("Условия", strong: true)), (0, Txt("Все группы можно отрицать с помощью «НЕ».", Muted, 13)))
            .Space(0, 14, 0, 8));
        Children.Add(_group);
        Loaded += (_, _) => _ability.Focus();
    }

    private void Capture(object sender, KeyEventArgs e)
    {
        if (!_key.IsReadOnly)
            return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin)
            return;
        if (key != Key.Escape)
        {
            List<string> pieces = [];
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) pieces.Add("Ctrl");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) pieces.Add("Alt");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) pieces.Add("Shift");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) pieces.Add("Win");
            pieces.Add(key is >= Key.D0 and <= Key.D9 ? (key - Key.D0).ToString() : key.ToString());
            _key.Text = string.Join("+", pieces);
        }
        EndCapture();
        _key.SelectAll();
    }

    private void EndCapture()
    {
        _key.IsReadOnly = false;
        _key.ClearValue(Control.BackgroundProperty);
        _hint.IsOpen = false;
        _key.ToolTip = "Введите сочетание вручную или нажмите кнопку записи справа";
    }

    public Rule Read()
    {
        var rule = new Rule(_ability.Text.Trim().Normalize(), _key.Text.Trim().Normalize(),
            (Aim)_aim.SelectedIndex, _group.Read(), _enabled.IsChecked == true);
        RotationValidation.Check(rule);
        return rule;
    }
}
