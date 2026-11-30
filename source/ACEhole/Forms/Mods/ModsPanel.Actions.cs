using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class ModsPanel
    {
        private const int ReloadSettleMs = 5000;

        private async Task<bool> Send(string action, string mod, string success)
        {
            var reply = await _host.RequestAsync(action, mod);

            if (reply.Ok)
            {
                if (success != null) _host.Report(success, false);
                return true;
            }

            _host.Report($"{mod}: {reply.Error}", true);
            MessageBox.Show(this, reply.Error, "MODs", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        private async Task SetModAsync(bool enable)
        {
            var mod = Selected;
            if (mod == null || mod.Locked) return;

            var action = enable ? "enable" : "disable";

            if (Live)
            {
                if (!enable && !Confirm($"Disable {mod.Folder} on the running server?", "Disable Mod")) return;
                await Send(action, mod.Folder, $"{mod.Folder} {action}d.");
            }
            else
            {
                ModCatalog.SetEnabled(ModFolder(mod), enable);
                _host.Report($"{mod.Folder} {action}d. This applies at the next server start.", false);
            }

            await RefreshAsync();
        }

        private async Task RestartAsync()
        {
            var mod = Selected;
            if (mod == null || !Live || !Confirm($"Restart {mod.Folder} on the running server?", "Restart Mod")) return;

            await Send("restart", mod.Folder, $"{mod.Folder} restarted.");
            await RefreshAsync();
        }

        private async Task RescanAsync()
        {
            if (!Live)
            {
                await RefreshAsync();
                _host.Report(_host.ServerRunning
                    ? "The mods folder was read again. ACEholeMod is needed to rescan the running server."
                    : "The mods folder was read again.", false);
                return;
            }

            if (!Confirm("ACE's rescan restarts every running mod, one after another. Players may notice.\n\nRescan now?", "Rescan Mods"))
                return;

            if (await Send("rescan", "Rescan", "Rescan started. The mod connection will drop and return."))
            {
                await Task.Delay(ReloadSettleMs);
                await RefreshAsync();
            }
        }

        private async Task InstallAsync()
        {
            await RefreshAsync();
            if (string.IsNullOrEmpty(_folder) || !Directory.Exists(_folder))
                throw new DirectoryNotFoundException("The mods folder was not found. Check the ACE Executable path in Settings.");

            string zip;
            using (var dialog = new OpenFileDialog { Title = "Install Mod", Filter = "Mod zip (*.zip)|*.zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                zip = dialog.FileName;
            }

            var package = await Task.Run(() => ModPackages.Inspect(zip));
            var current = _mods.FirstOrDefault(m => string.Equals(m.Folder, package.Folder, StringComparison.OrdinalIgnoreCase));

            if (string.Equals(package.Folder, ModCatalog.OwnMod, StringComparison.OrdinalIgnoreCase) && _host.ServerRunning)
                throw new IOException("Stop the server before updating ACEholeMod.");

            var what = current == null
                ? $"Install the new mod {package.Folder} {package.Version}?"
                : $"Replace {package.Folder} {current.Version} with {package.Version}?\n\nThe current version is saved first. Your Settings.json and your on or off choice are kept.";

            if (!Confirm($"{what}\n\n{package.Files.Count} files. A mod runs code inside your server: only install mods from sources you trust.", "Install Mod"))
                return;

            await ReplaceFiles(package.Folder, current,
                () => ModPackages.Install(package, _folder, _host.BackupRoot),
                $"{package.Folder} {package.Version} installed.");

            if (current == null && Live &&
                Confirm("The new mod is in place. Rescan now so the server loads it? This restarts every running mod.", "Rescan Mods"))
            {
                if (await Send("rescan", "Rescan", "Rescan started."))
                    await Task.Delay(ReloadSettleMs);
            }

            await RefreshAsync();
            SelectFolder(package.Folder);
            SelectionChanged();
        }

        private async Task RollBackAsync()
        {
            var mod = Selected;
            if (mod == null) return;

            var backups = ModPackages.Backups(mod.Folder, _host.BackupRoot);
            if (UiKit.Choose(this, "Roll Back", $"Saved versions of {mod.Folder}:", backups.Cast<object>().ToArray()) is not ModBackup chosen)
                return;

            var answer = MessageBox.Show(this,
                $"Roll {mod.Folder} back to version {chosen.Version}.\n\nThe current files are saved first.\n\n" +
                "Yes: also restore the settings and data saved with that version.\n" +
                "No: restore the program only and keep today's settings and data.",
                "Roll Back", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);

            if (answer == DialogResult.Cancel) return;

            await ReplaceFiles(mod.Folder, mod,
                () => ModPackages.Restore(chosen, ModFolder(mod), _host.BackupRoot, answer == DialogResult.Yes),
                $"{mod.Folder} rolled back to version {chosen.Version}.");

            await RefreshAsync();
        }

        private async Task ReplaceFiles(string folder, ModEntry current, Action replace, string success)
        {
            bool live = Live && current != null && !current.Locked && current.Status != ModCatalog.NotScanned;
            bool wasRunning = live && current.Status == "Active";

            if (wasRunning && !await Send("stop", folder, null)) return;

            try
            {
                await Task.Run(replace);
            }
            catch
            {
                if (wasRunning) await Send("start", folder, null);
                throw;
            }

            _host.Report(success, false);

            if (!live) return;

            await Task.Delay(ReloadSettleMs);
            var mods = await Read<List<ModEntry>>("mods");
            var after = mods?.FirstOrDefault(m => string.Equals(m.Folder, folder, StringComparison.OrdinalIgnoreCase));
            if (after == null) return;

            if (wasRunning && after.Status != "Active")
                await Send("start", folder, $"{folder} started again.");
            else if (!wasRunning && after.Status == "Active")
                await Send("stop", folder, $"{folder} was kept off.");

            if (!after.HotReload)
                MessageBox.Show(this, $"{folder} has hot reload turned off. Restart the server to run the new files.", "MODs",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowProfiles()
        {
            var profiles = new ModProfiles(_host.ProfilesPath);
            var menu = new ContextMenuStrip();

            var save = new ToolStripMenuItem("Save Current as Profile...");
            save.Click += async (s, e) => await Run(SaveProfileAsync);
            menu.Items.Add(save);

            if (profiles.Items.Count > 0) menu.Items.Add(new ToolStripSeparator());

            foreach (var profile in profiles.Items)
            {
                var name = profile.Name;
                var item = new ToolStripMenuItem(name.Replace("&", "&&"));
                item.DropDownItems.Add("Apply", null, async (s, e) => await Run(() => ApplyProfileAsync(name)));
                item.DropDownItems.Add("Delete", null, async (s, e) => await Run(() => DeleteProfileAsync(name)));
                menu.Items.Add(item);
            }

            if (profiles.Error != null)
                menu.Items.Add(new ToolStripMenuItem(profiles.Error) { Enabled = false });

            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(_profileButton, 0, _profileButton.Height);
        }

        private async Task SaveProfileAsync()
        {
            await RefreshAsync();

            var name = UiKit.Ask(this, "Save Profile", "Name for the mods that are enabled now:");
            if (string.IsNullOrWhiteSpace(name)) return;

            var profiles = new ModProfiles(_host.ProfilesPath);
            if (profiles.Find(name) != null && !Confirm($"Replace the profile {name}?", "Save Profile")) return;

            profiles.Capture(name, _mods);
            _host.Report($"Profile {name} saved: {profiles.Find(name).Mods.Count(m => m.Value)} mods enabled.", false);
        }

        private async Task ApplyProfileAsync(string name)
        {
            await RefreshAsync();

            var profile = new ModProfiles(_host.ProfilesPath).Find(name);
            if (profile == null) return;

            var changes = ModProfiles.Changes(profile, _mods);
            if (changes.Count == 0)
            {
                MessageBox.Show(this, $"The mods already match the profile {name}.", "Profiles", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var list = string.Join("\n", changes.Select(c => $"{(c.Enable ? "Enable" : "Disable")}  {c.Folder}"));
            var when = Live ? "now, on the running server" : "at the next server start";
            if (!Confirm($"Apply the profile {name} {when}?\n\n{list}", "Apply Profile")) return;

            var failed = new List<string>();
            foreach (var change in changes)
            {
                var mod = _mods.First(m => m.Folder == change.Folder);

                if (Live && mod.Status != ModCatalog.NotScanned)
                {
                    var reply = await _host.RequestAsync(change.Enable ? "enable" : "disable", change.Folder);
                    if (!reply.Ok) failed.Add($"{change.Folder}: {reply.Error}");
                }
                else
                    ModCatalog.SetEnabled(ModFolder(mod), change.Enable);
            }

            await RefreshAsync();

            if (failed.Count > 0)
                throw new IOException($"The profile {name} was applied except for:\n{string.Join("\n", failed)}");

            _host.Report($"Profile {name} applied: {changes.Count} change(s).", false);
        }

        private Task DeleteProfileAsync(string name)
        {
            if (Confirm($"Delete the profile {name}? No mods are changed.", "Delete Profile"))
            {
                new ModProfiles(_host.ProfilesPath).Delete(name);
                _host.Report($"Profile {name} deleted.", false);
            }
            return Task.CompletedTask;
        }
    }
}
