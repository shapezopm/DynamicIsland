using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland;

public partial class ActivitiesView : UserControl
{
    public event Action? Back, Rescan;
    void MeterChanged(object sender,DependencyPropertyChangedEventArgs e)
    {
        if(sender is not Ring ring || e.NewValue is not LiveTask task) return;
        double start=(e.OldValue as LiveTask)?.Fraction??task.Fraction, end=task.Fraction;
        ring.BeginAnimation(Ring.ProgressProperty,null);
        if(ring.IsVisible && SystemParameters.ClientAreaAnimation && end>start && e.OldValue is LiveTask old && old.Identity.Equals(task.Identity))
            ring.BeginAnimation(Ring.ProgressProperty,new System.Windows.Media.Animation.DoubleAnimation(start,end,Motion.Ms(280)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
    }

    readonly HashSet<object> pending = new();
    readonly HashSet<object> failed = new();

    void SyncButtons()
    {
        foreach (ContentPresenter row in Tasks.Children)
            if (row.Content is LiveTask task && row.ContentTemplate.FindName("Command", row) is TransferButton button)
                button.Status(pending.Contains(task.Identity), failed.Contains(task.Identity));
    }

    async void Command_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not TransferButton { DataContext: LiveTask task } || !task.CanControl) return;
        var id = task.Identity;
        if (!pending.Add(id)) return;
        failed.Remove(id);
        SyncButtons();
        bool done = false;
        try
        {
            done = await Task.Run(() => OperationControl.Run(task));
            Rescan?.Invoke();
            await Task.Delay(280);
        }
        catch (Exception ex) { App.Log(ex); }
        finally
        {
            pending.Remove(id);
            if (!done) failed.Add(id);
            SyncButtons();
            Rescan?.Invoke();
        }
        if (!done)
        {
            await Task.Delay(1600);
            failed.Remove(id);
            SyncButtons();
        }
    }

    public ActivitiesView() => InitializeComponent();

    internal void ReleaseRows() => Tasks.Children.Clear();

    internal void Refresh(LiveTask[] tasks)
    {

        // Keep the moving arrows in place while sizes and percentages change.
        var rows = Tasks.Children;
        if (rows.Count > tasks.Length) rows.RemoveRange(tasks.Length, rows.Count - tasks.Length);
        for (int i = 0; i < tasks.Length; i++)
        {
            if (i == rows.Count) rows.Add(new ContentPresenter { ContentTemplate = (DataTemplate)Resources["TaskRow"] });
            var row = (ContentPresenter)rows[i];
            if (!Equals(row.Content, tasks[i])) row.Content = tasks[i];
            row.ApplyTemplate();
        }
        SyncButtons();
        Height = 56 + Math.Max(68, 54 * Math.Min(tasks.Length, 5));
        Hint.SetVisible(tasks.Length == 0);
        Hint.Text = !Settings.Activities ? IslandLocale.T("system.actEnable","Следить за окнами операций и файлами в папке «Загрузки» на этом компьютере.")

            : Settings.GameMode ? IslandLocale.T("system.gamePause","Отслеживание приостановлено в игровом режиме.")
            : IslandLocale.T("system.actEmpty","Пока нет операций. Здесь появятся загрузки и прогресс работы с файлами.");
    }

    void Back_Click(object sender, RoutedEventArgs e) => Back?.Invoke();
}
