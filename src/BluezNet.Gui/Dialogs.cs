using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace BluezNet.Gui;

/// <summary>
/// Tiny programmatic modal dialogs used by the pairing agent (confirm / prompt / info).
/// Kept code-only so the agent has no XAML dependency. All calls marshal onto the UI thread.
/// </summary>
public static class Dialogs
{
    public static Task<bool> ConfirmAsync(Window? owner, string title, string message)
        => OnUiAsync(async () =>
        {
            var tcs = new TaskCompletionSource<bool>();
            var yes = new Button { Content = "Yes", MinWidth = 80, IsDefault = true };
            var no = new Button { Content = "No", MinWidth = 80, IsCancel = true };
            var dlg = BuildDialog(title, message, yes, no);
            yes.Click += (_, _) => { tcs.TrySetResult(true); dlg.Close(); };
            no.Click += (_, _) => { tcs.TrySetResult(false); dlg.Close(); };
            dlg.Closed += (_, _) => tcs.TrySetResult(false);
            await ShowAsync(dlg, owner);
            return await tcs.Task;
        });

    public static Task<string?> PromptAsync(Window? owner, string title, string message, bool numeric)
        => OnUiAsync(async () =>
        {
            var tcs = new TaskCompletionSource<string?>();
            var input = new TextBox { Watermark = numeric ? "0-999999" : "PIN", Margin = new(0, 8, 0, 0) };
            var ok = new Button { Content = "OK", MinWidth = 80, IsDefault = true };
            var cancel = new Button { Content = "Cancel", MinWidth = 80, IsCancel = true };
            var dlg = BuildDialog(title, message, ok, cancel, input);
            ok.Click += (_, _) => { tcs.TrySetResult(input.Text); dlg.Close(); };
            cancel.Click += (_, _) => { tcs.TrySetResult(null); dlg.Close(); };
            dlg.Closed += (_, _) => tcs.TrySetResult(null);
            input.AttachedToVisualTree += (_, _) => input.Focus();
            await ShowAsync(dlg, owner);
            return await tcs.Task;
        });

    public static Task InfoAsync(Window? owner, string title, string message)
        => OnUiAsync(async () =>
        {
            var tcs = new TaskCompletionSource();
            var ok = new Button { Content = "OK", MinWidth = 80, IsDefault = true };
            var dlg = BuildDialog(title, message, ok, null);
            ok.Click += (_, _) => dlg.Close();
            dlg.Closed += (_, _) => tcs.TrySetResult();
            await ShowAsync(dlg, owner);
            await tcs.Task;
            return true;
        });

    private static Window BuildDialog(string title, string message,
        Button primary, Button? secondary, Control? extra = null)
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new(0, 16, 0, 0),
        };
        if (secondary is not null) buttons.Children.Add(secondary);
        buttons.Children.Add(primary);

        var stack = new StackPanel { Margin = new(20), Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        if (extra is not null) stack.Children.Add(extra);
        stack.Children.Add(buttons);

        return new Window
        {
            Title = title,
            Content = stack,
            Width = 380,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
        };
    }

    private static async Task ShowAsync(Window dlg, Window? owner)
    {
        if (owner is not null)
            await dlg.ShowDialog(owner);
        else
            dlg.Show();
    }

    private static Task<T> OnUiAsync<T>(Func<Task<T>> action)
        => Dispatcher.UIThread.CheckAccess()
            ? action()
            : Dispatcher.UIThread.InvokeAsync(action);
}