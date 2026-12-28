using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Проверка команд редактора через его настоящие диалоги с изолированным хранилищем.</summary>
public class DialogTests
{
    /// <summary>Проходим создание, копирование, переименование, удаление, отмену и смену владельца.</summary>
    [Fact]
    public void CreateCopyRenameDeleteCancelAndSwitchOwnersThroughActualDialogs() => Run(home =>
    {
        var screen = Open(home, 860, 796);
        var owner = new Window
        {
            Width = 860, Height = 796, Left = -12000, Top = -12000, ShowInTaskbar = false, ShowActivated = false,
            WindowStyle = WindowStyle.None, Content = screen
        };
        owner.Show();
        try
        {
            screen.Press("tab.Rotations");
            void Submit(string command, Action<FrameworkElement> edit, bool cancel = false)
            {
                Exception? error = null;
                screen.Dispatcher.BeginInvoke(() =>
                {
                    EditDialog? dialog = null;
                    try
                    {
                        dialog = Assert.Single(owner.OwnedWindows.OfType<EditDialog>());
                        var body = (FrameworkElement)dialog.Content;
                        edit(body);
                        body.Find<Button>(cancel ? "dialog.cancel" : "dialog.save")
                            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        Assert.False(dialog.IsVisible, body.Find<TextBlock>("dialog.error").Text);
                    }
                    catch (Exception ex) { error = ex; }
                    finally { if (dialog?.IsVisible == true) dialog.Close(); }
                }, DispatcherPriority.ApplicationIdle);
                screen.Press(command);
                if (error != null)
                    ExceptionDispatchInfo.Capture(error).Throw();
            }
            void Name(string command, string name) =>
                Submit(command, root => root.Find<TextBox>("rotation.name").Text = name);
            Library Load() => new RotationStore(home).Load("Тест");

            Name("rotation.new", "Поддержка");
            Assert.Empty(Load().Profile.Active!.Rules);
            Submit("rule.add", dialog =>
            {
                dialog.Find<TextBox>("rule.ability").Text = "Исцеление";
                dialog.Find<TextBox>("rule.key").Text = "Alt+2";
                dialog.Find<ComboBox>("rule.aim").SelectedIndex = (int)Aim.Ally;
                dialog.Find<Button>("group.test").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                dialog.UpdateLayout();
                dialog.Find<ComboBox>("test.metric").SelectedIndex = (int)Metric.AllyHealth;
                dialog.UpdateLayout();
                dialog.Find<ComboBox>("test.operator").SelectedIndex = (int)Compare.AtMost;
                dialog.Find<TextBox>("test.value").Text = "60";
                dialog.UpdateLayout();
                dialog.Capture("action-dialog");
            });
            Assert.Equal("Исцеление", Assert.Single(Load().Profile.Active!.Rules).Ability);
            Name("rotation.copy", "Поддержка 2");
            Submit("edit.0", body => body.Find<TextBox>("rule.ability").Text = "Отмена", true);
            Assert.Equal("Исцеление", Assert.Single(Load().Profile.Active!.Rules).Ability);
            Name("rotation.rename", "Копия");
            Submit("remove.0", _ => { });
            Assert.Empty(Load().Profile.Active!.Rules);
            Submit("rotation.delete", _ => { });
            Assert.Equal("Поддержка", Load().Profile.Active!.Name);
            Submit("profile.new", body =>
            {
                body.Find<TextBox>("profile.character").Text = "Искра";
                body.Find<TextBox>("profile.spec").Text = "Свет";
            });
            Assert.Null(Load().Profile.Active);
            Name("rotation.new", "Другая");
            screen.Choose("rotation.profile", 0);
            Assert.Equal("Поддержка", Load().Profile.Active!.Name);
            Assert.Equal("Исцеление", Assert.Single(Load().Profile.Active!.Rules).Ability);
            Assert.Equal("Другая", Load().Open("Искра", "Свет").Profile.Active!.Name);
        }
        finally { owner.Close(); }
    });
}
