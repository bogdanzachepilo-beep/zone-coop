namespace ZoneCoop;
internal sealed partial class MainForm
{
    private PlayerProfiles ProfilesStore => new(Program.DataRoot);
    private GameProfile ResolveProfile(string gameDirectory)
    {
        var store = ProfilesStore;
        if (_preferences.ProfileDirectory is string selected) return store.Existing(gameDirectory, selected);
        var existing = GameFiles.ReadProfile(gameDirectory); store.Register(existing); _preferences.ProfileDirectory = existing.ProfileDirectory; SavePreferences(); return existing;
    }
    private void Profiles()
    {
        if (_busy && _game is not null) return;
        if (_preferences.GameDir is null) { Settings(); if (_preferences.GameDir is null) return; }
        try { _ = PlayerProfiles.ValidateGame(_preferences.GameDir); }
        catch (Exception error) { MessageBox.Show(error.Message, "Профілі Zone Coop"); return; }
        var game = _preferences.GameDir; var store = ProfilesStore;
        try { store.Register(GameFiles.ReadProfile(game)); } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
        using var dialog = new Form { Text = "Профілі Zone Coop", Icon = Icon, ClientSize = new Size(660, 400), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = Background, ForeColor = Ink, Font = Font };
        var title = TextLabel("Обери свого персонажа", 17, Ink); title.Location = new Point(24, 20); dialog.Controls.Add(title);
        var explanation = TextLabel("Новий профіль — новий персонаж на сервері.\nЩоб продовжити гру, обери наявний профіль у списку.", 10, Muted); explanation.Location = new Point(24, 60); dialog.Controls.Add(explanation);
        var list = new ComboBox { Location = new Point(24, 121), Width = 402, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Nick" }; dialog.Controls.Add(list);
        var select = Button("Обрати", true); select.SetBounds(448, 119, 186, 36); dialog.Controls.Add(select);
        var newCaption = TextLabel("СТВОРИТИ ПРОФІЛЬ ZONE COOP", 8, Accent); newCaption.Location = new Point(24, 202); dialog.Controls.Add(newCaption);
        var nick = new TextBox { Location = new Point(24, 231), Width = 402, PlaceholderText = "Нік: 2–24 латинські літери або цифри" }; dialog.Controls.Add(nick);
        var create = Button("Створити профіль"); create.SetBounds(448, 228, 186, 37); dialog.Controls.Add(create);
        var info = TextLabel("Доступно до 3 локальних профілів Zone Coop.\nКожен новий профіль отримує власний ключ персонажа.\nНаявні профілі та їхній прогрес зберігаються.", 9, Muted); info.Location = new Point(24, 304); dialog.Controls.Add(info);
        void LoadList()
        {
            list.Items.Clear(); foreach (var profile in store.List(game)) list.Items.Add(profile);
            if (list.Items.Count > 0) { list.SelectedIndex = 0; for (int i = 0; i < list.Items.Count; i++) if (list.Items[i] is GameProfile candidate && candidate.ProfileDirectory.Equals(_preferences.ProfileDirectory, StringComparison.OrdinalIgnoreCase)) list.SelectedIndex = i; }
            select.Enabled = list.Items.Count > 0;
            create.Enabled = list.Items.Count < PlayerProfiles.MaximumProfiles;
            newCaption.Text = "ПРОФІЛІ: " + list.Items.Count + " / " + PlayerProfiles.MaximumProfiles;
        }
        void Choose(GameProfile profile) { _game = profile; _preferences.ProfileDirectory = profile.ProfileDirectory; _preferences.GameDir = game; SavePreferences(); _status.Text = "Обрано профіль " + profile.Nick; dialog.DialogResult = DialogResult.OK; }
        select.Click += (_, _) => { if (list.SelectedItem is GameProfile profile) Choose(profile); };
        create.Click += (_, _) => { try { var screen = Screen.FromControl(this).Bounds; var settings = new[] { "renderer renderer_r4", "rs_screenmode borderless", "vid_mode " + screen.Width + "x" + screen.Height, "rs_v_sync off" }; Choose(store.Create(game, nick.Text, settings)); } catch (Exception error) { MessageBox.Show(error.Message, "Створення профілю", MessageBoxButtons.OK, MessageBoxIcon.Information); } };
        try { LoadList(); dialog.ShowDialog(this); RefreshDetails(); } catch (Exception error) { MessageBox.Show(error.Message, "Профілі Zone Coop"); }
    }
}
