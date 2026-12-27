using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SimsLegacy
{
    internal sealed partial class MainWindow
    {
        private Dialog activePage;
        private bool exitWithoutSaving;

        private async Task<T> RunWithProgress<T>(string heading, Func<T> work, Control owner = null)
        {
            using (var dialog = new Dialog(heading, 570, 160, "", null) { Busy = true })
            {
                dialog.Add(new ProgressBar { Style = ProgressBarStyle.Marquee, Height = 14 });
                var displayed = dialog.OpenAsync(owner ?? this);
                T result;
                try { result = await Task.Run(work); }
                finally { dialog.Finish(DialogResult.OK); }
                await displayed;
                return result;
            }
        }

        private async Task WaitForWorkspace()
        {
            while (activePage != null && !IsDisposed && !Disposing)
            {
                await activePage.ClosedTask;
                await Task.Yield();
            }
        }

        // Keep the previous controls alive, including any selection, scroll offset and draft.
        internal void Present(Dialog next)
        {
            var previous = activePage;
            Control focus = ActiveControl;
            while (focus is ContainerControl && ((ContainerControl)focus).ActiveControl != null)
                focus = ((ContainerControl)focus).ActiveControl;
            if (previous != null) previous.Hide();
            else masthead.Visible = workspace.Visible = statusBar.Visible = false;
            activePage = next;
            Controls.Add(next);
            next.BringToFront();
            LayoutPage();
            AcceptButton = next.Busy ? null : next.SaveButton;
            next.SelectNextControl(null, true, true, true, false);
            // Detach synchronously so a sidebar click can open another page in the same event.
            next.Dismiss = () =>
            {
                Controls.Remove(next);
                activePage = previous;
                AcceptButton = previous == null || previous.Busy ? null : previous.SaveButton;
                if (previous == null)
                {
                    masthead.Visible = workspace.Visible = statusBar.Visible = true;
                    rail.Visible = rail.Enabled = true;
                    HighlightPage(page);
                }
                else
                {
                    previous.Show();
                    LayoutPage();
                }
                if (focus != null && focus.CanFocus) focus.Focus();
            };
        }

        private void LayoutPage()
        {
            if (activePage == null) return;
            bool wide = ClientSize.Width - RailEnd - 19 < activePage.PageWidth;
            rail.Visible = !wide;
            rail.Enabled = activePage.NavigationPage;
            int left = wide ? 19 : RailEnd;
            int top = CaptionHeight + 12;
            activePage.SetBounds(left, top, Math.Max(1, ClientSize.Width - left - 19), Math.Max(1, ClientSize.Height - top - 15));
            activePage.LayoutPage();
            HighlightPage(activePage.NavigationPage ? activePage.Text : page);
        }

        private void HighlightPage(string name)
        {
            foreach (var button in rail.Controls.OfType<ActionButton>())
            {
                bool current = (string)button.Tag == name;
                button.Surface = current ? Theme.SidebarActive : Color.Transparent;
                button.ForeColor = current ? Theme.Lime : Theme.SidebarText;
                button.Invalidate();
            }
        }

        private async void ConfirmExit()
        {
            if (await AppNotice.Present(this, "Изменения не сохранены. Закрыть приложение?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            exitWithoutSaving = true;
            Close();
        }
    }
}
