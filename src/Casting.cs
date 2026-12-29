using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Studio
{
    void RolesPanel()
    {
        if (p == null || busy || studioOpen) return;
        Pause();
        var box = new StackPanel { Margin = new(18) };
        var dialog = Sheet(L("Distribution et répliques", "Cast and lines"), box, 810);
        var who = new WrapPanel();
        box.Children.Add(who);
        var filter = Choice(180, "");
        who.Children.Add(filter);
        TextBox Entry(Panel panel, string label, int width)
        {
            panel.Children.Add(Caption(label));
            var field = new TextBox { Width = width, Padding = new(7), MaxLength = 70, Margin = new(4), VerticalContentAlignment = VerticalAlignment.Center };
            panel.Children.Add(field);
            return field;
        }
        var role = Entry(who,L("Rôle", "Role"),125);
        var actor = Entry(who,L("Comédien", "Actor"),140);
        var editRow = new WrapPanel();
        box.Children.Add(editRow);
        var progressLabel = Caption("",14,"E6B572");
        box.Children.Add(progressLabel);
        var find = new WrapPanel();
        box.Children.Add(find);
        var search = Entry(find,L("Rechercher", "Search"),195);
        var states = Choice(160,L("Tous les états","All states"),L("À faire","To do"),L("À revoir","Review"),L("Validées","Approved"), L("Mots incertains","Uncertain words"));
        find.Children.Add(states);
        var rows = new ListBox { Height = Math.Clamp(ActualHeight * .35,130,320), Background=B("181815"), BorderThickness=new(0), Foreground=B("F5ECDD"), Margin=new(4,8,4,8) };
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        box.Children.Add(rows);
        var actions = new WrapPanel();
        box.Children.Add(actions);
        string[] keys = [];
        string Key() => filter.SelectedIndex > 0 && filter.SelectedIndex <= keys.Length ? keys[filter.SelectedIndex - 1] : null;
        DialogueLine Current() => (rows.SelectedItem as ListBoxItem)?.Tag as DialogueLine;
        string TextState(string id) => p.lineStates.GetValueOrDefault(id,"todo");
        void Render(string select = null)
        {
            rows.Items.Clear();
            var text = search.Text.Trim();
            var all = p.Lines().Where(x => Key() == null || x.speaker == Key()).ToList();
            int approved = all.Count(x => TextState(x.id) == "approved");
            progressLabel.Text = $"{approved} / {all.Count} " + L("répliques validées", "lines approved") + $"     ·     {p.takes.Count} " + L("prises", "takes");
            foreach (var line in all)
            {
                if (!line.text.Contains(text,StringComparison.CurrentCultureIgnoreCase)) continue;
                var uncertain = line.words.Any(w => w.confidence is < .65);
                var state = TextState(line.id);
                if (states.SelectedIndex switch { 1 => state!="todo", 2 => state!="review", 3 => state!="approved", 4 => !uncertain, _ => false }) continue;
                var flag = state == "approved" ? "✓" : state == "review" ? "!" : "·";
                var item = new ListBoxItem { Tag=line, Padding=new(8), Foreground=B(uncertain ? "E8BE81" : "F3EDE2"),
                    Content = new TextBlock { Text = $"{flag}   {TimeSpan.FromTicks(line.inUs*10):hh\\:mm\\:ss}   {p.speakers[line.speaker]}   {line.text}", TextWrapping=TextWrapping.Wrap } };
                rows.Items.Add(item);
                if (line.id == select) rows.SelectedItem = item;
            }
            if (rows.SelectedIndex < 0 && rows.Items.Count>0) rows.SelectedIndex = 0;
            if (rows.SelectedItem != null) rows.ScrollIntoView(rows.SelectedItem);
        }
        void Fill(string key)
        {
            keys = p.speakers.Keys.ToArray();
            filter.ItemsSource = new[] { L("Tous les rôles","All roles") }.Concat(keys.Select(k => p.speakers[k])).ToArray();
            filter.SelectedIndex = Array.IndexOf(keys,key)+1;
        }
        filter.SelectionChanged += (_,_) =>
        {
            var k=Key();
            role.Text = k == null ? "" : p.speakers[k];
            actor.Text = k == null ? "" : p.actors.GetValueOrDefault(k,"");
            Render();
        };
        search.TextChanged += (_,_)=>Render();
        states.SelectionChanged += (_,_)=>Render();
        void CommitRole(bool add)
        {
            var k = add ? Guid.NewGuid().ToString("N") : Key();
            if (k == null || string.IsNullOrWhiteSpace(role.Text) || add && p.speakers.Count >= Project.MaxSpeakers)
                throw new InvalidOperationException(L("Choisissez ou nommez un rôle (24 maximum).", "Choose or name a role (24 maximum)."));
            Remember();
            p.speakers[k] = role.Text.Trim();
            if (string.IsNullOrWhiteSpace(actor.Text)) p.actors.Remove(k);
            else p.actors[k] = actor.Text.Trim();
            Refresh(); Fill(k);
        }
        Btn(editRow,L("Modifier le rôle", "Update role"),()=>CommitRole(false));
        Btn(editRow,L("Ajouter comme rôle", "Add as new role"),()=>CommitRole(true));
        Btn(editRow,L("Couper avant le mot sélectionné", "Break before selected word"),()=>
        {
            if (selected is not Word w) return;
            Remember();
            if (!p.lineBreaks.Remove(w.id)) p.lineBreaks.Add(w.id);
            Refresh(); list.SelectedItem=w;Render(w.id);
        });
        void SetState(string state)
        {
            if (Current() is not DialogueLine line) return;
            Remember();p.lineStates[line.id]=state;
            Refresh();Render(line.id);
        }
        void SeekLine(bool record)
        {
            if (Current() is not DialogueLine line) return;
            dialog.Close();
            list.SelectedItem=line.words[0]; list.ScrollIntoView(line.words[0]);
            Jump(line.inUs/1e6);
            if (record) Takes();
        }
        Btn(actions,L("À faire","To do"),()=>SetState("todo"));
        Btn(actions,L("À revoir","Review"),()=>SetState("review"));
        Btn(actions,L("Valider","Approve"),()=>SetState("approved"));
        Btn(actions,L("Aller à la réplique","Go to line"),()=>SeekLine(false));
        Btn(actions,L("Réanalyser","Reanalyze"),()=>{
            if(Current() is not DialogueLine line) return;
            dialog.Close();
            Reanalyze(line);
        });
        Btn(actions,L("Enregistrer dans le studio","Record in studio"),()=>SeekLine(true),true);
        rows.MouseDoubleClick += (_,_) => SeekLine(false);
        Fill(null); Render(selected?.id);
        dialog.ShowDialog();
    }
}
