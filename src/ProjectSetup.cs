using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

partial class Studio
{
    sealed record Preparation(string Path, int Mode);
    Preparation nextProject;
    void PrepareNewProject(string source)
    {
        if (busy || studioOpen) return;
        var box = new StackPanel { Margin = new(22) };
        var dialog = Sheet(L("Nouveau projet", "New project"), box, 610);
        var mediaName = Caption(Path.GetFileName(source), 15, "E6B572");
        mediaName.TextWrapping = TextWrapping.Wrap;
        box.Children.Add(mediaName);
        var name = new TextBox { Text = Path.GetFileNameWithoutExtension(source), Margin = new(5), Padding = new(8), MaxLength = 100 };
        var folder = new TextBox { IsReadOnly = true, Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Padding = new(7), Margin = new(4), VerticalContentAlignment = VerticalAlignment.Center };
        box.Children.Add(Caption(L("Nom du projet", "Project name")));
        box.Children.Add(name);
        box.Children.Add(Caption(L("Emplacement du fichier .odub", "Destination for the .odub file")));
        var dest = new DockPanel();
        var choose = Btn(dest,L("Parcourir…","Browse…"),()=>{
            var picker=new OpenFolderDialog();
            if(picker.ShowDialog(dialog)==true) folder.Text=picker.FolderName;
        });
        DockPanel.SetDock(choose,Dock.Right);
        dest.Children.Add(folder);
        box.Children.Add(dest);
        box.Children.Add(Caption(L("Préparation", "Preparation")));
        var mode=Choice(400,L("Montage manuel · sans IA", "Manual editing · no AI"),L("Guidée · choisir les réglages IA","Guided · choose AI settings"),L("Automatique · transcrire et atténuer","Automatic · transcribe and reduce voices"));
        mode.HorizontalAlignment=HorizontalAlignment.Left;
        box.Children.Add(mode);
        var details=Caption(L("La vidéo sera intégrée à la première sauvegarde. Les pistes audio multiples peuvent être écoutées avant le montage.", "The video is embedded on first save. You can preview multiple audio tracks before editing."));
        details.TextWrapping=TextWrapping.Wrap;
        box.Children.Add(details);
        string file=null;
        Btn(box,L("Créer le projet","Create project"),()=>{
            var title=name.Text.Trim().TrimEnd('.');
            if(title.Length==0 || title.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || !Directory.Exists(folder.Text))
                throw new IOException(L("Nom ou emplacement incorrect.","Invalid name or location."));
            file=Path.Combine(folder.Text,title+".odub");
            if(File.Exists(file)) throw new IOException(L("Ce projet existe déjà. Choisissez un autre nom.","This project already exists. Choose another name."));
            dialog.DialogResult=true;
        },true).Margin=new(4,16,4,4);
        if(dialog.ShowDialog()==true) Job("convert",source,new(file,mode.SelectedIndex));
    }

    async void CompletePreparation()
    {
        var plan=nextProject;
        nextProject=null;
        if(plan==null || p==null)return;
        var current=p;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        if(p!=current || busy || !IsVisible)return;
        renamed=true;
        fileName.Text=Path.GetFileName(plan.Path);
        Begin();
        try
        {
            if(File.Exists(plan.Path)) throw new IOException(L("La destination existe déjà.","Destination already exists."));
            var cancel=operation.Token;
            var stage=plan.Path+"."+Guid.NewGuid().ToString("N")+".preparing";
            try
            {
                var saved=await Task.Run(()=>current.Save(stage,video,null,cancel,x=>Dispatcher.InvokeAsync(()=>Report(x))));
                File.Move(stage,plan.Path);
                p=saved;
                projectPath=plan.Path;
                projectWriteTime=File.GetLastWriteTimeUtc(projectPath);
                Recent(projectPath);
                renamed=false;
            }
            finally { if(File.Exists(stage)) File.Delete(stage); }
        }
        catch(OperationCanceledException) { return; }
        catch(Exception ex) { MessageBox.Show(this,ex.Message,"OpenDub");return; }
        finally { Finish(); }
        if(plan.Mode==1) Settings(false);
        if(plan.Mode==2) Job("both");
    }
}
