using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

partial class Studio
{
    static string WorkerPath => Path.Combine(AppContext.BaseDirectory, "worker.py");
    async Task<string> PreparePython()
    {
        if (File.Exists(Python)) return Python;
        string env = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenDub","venv");
        string py = Path.Combine(env,"Scripts","python.exe");
        if (!File.Exists(py)) await Run("py","-3.12","-m","venv",env);
        if (!File.Exists(Path.Combine(env,"ready-v1")))
        {
            await Run(py,"-m","pip","install","faster-whisper==1.2.1","onnxruntime==1.23.2","scipy==1.16.3","sherpa-onnx==2.0.4");
            File.WriteAllText(Path.Combine(env,"ready-v1"),"1");
        }
        return py;
    }
    void ModelCenter()
    {
        if (busy) return;
        var box = new StackPanel { Margin = new(20) };
        var dialog = Sheet(L("Modèles IA", "AI models"),box,595);
        var note = Caption(L("Le traitement reste local. L’installation peut télécharger des dépendances Python et le modèle choisi.", "Processing stays local. Setup may download Python packages and the selected model."));
        note.TextWrapping = TextWrapping.Wrap;
        box.Children.Add(note);
        string requested = null;
        void Component(string key,string name,string path)
        {
            var row = new DockPanel { Margin = new(2,7,2,7) };
            box.Children.Add(row);
            var file = new FileInfo(Path.Combine(Data,path));
            var label = file.Exists ? L("Vérifier", "Verify") : L("Télécharger", "Download");
            var button = Btn(row,label,()=>{ requested=key;dialog.Close(); });
            DockPanel.SetDock(button,Dock.Right);
            row.Children.Add(Caption(name + (file.Exists ? $"   ·   {file.Length / 1048576d:0} MiB" : ""),15));
        }
        Component("base","Whisper Base","hf/hub/models--Systran--faster-whisper-base/snapshots/ebe41f70d5b6dfa9166e2c581c45c9c0cfc57b66/model.bin");
        Component("small","Whisper Small","hf/hub/models--Systran--faster-whisper-small/snapshots/536b0662742c02347bc0e980a01041f333bce120/model.bin");
        Component("speaker",L("3D-Speaker · rôles","3D-Speaker · roles"),"speaker.onnx");
        Component("HQ3",L("HQ3 · atténuation","HQ3 · voice reduction"),"HQ3.onnx");
        Component("CUDA", "NVIDIA cuBLAS 12 · CUDA", "cuda/nvidia/cublas/bin/cublas64_12.dll");
        Btn(box,L("Diagnostic matériel et intégrité","Hardware and integrity check"),()=>{requested="check";dialog.Close();}, true);
        dialog.ShowDialog();
        if (requested == "check") InspectModels();
        else if (requested != null) FetchModel(requested);
    }
    async void FetchModel(string key)
    {
        if (key == "CUDA")
        {
            if (MessageBox.Show(this,L("Installer cuBLAS dans les données locales (553 Mo) et activer CUDA ? Nécessite un GPU NVIDIA compatible et les pilotes à jour.", "Install cuBLAS in local data (553 MB) and enable CUDA? Requires a compatible NVIDIA GPU and current drivers."),key,MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        }
        else if (MessageBox.Show(this,L("Vérifier ce modèle et télécharger les composants manquants ?", "Verify this model and download missing components?"),key,MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Begin();
        try
        {
            if (key == "CUDA")
            {
                var folder=Path.Combine(Data,"cuda");
                var python=await PreparePython();
                if (!File.Exists(Path.Combine(folder,"nvidia","cublas","bin","cublas64_12.dll")))
                    await Run(python,"-m","pip","install","--only-binary=:all:","--no-deps","--target",folder,"nvidia-cublas-cu12==12.9.1.4");
                await Run(python,WorkerPath,"probe","-","-","CUDA");
                prefs=prefs with {UseGpu=true};
                File.WriteAllText(PreferencesPath, JsonSerializer.Serialize(prefs));
                MessageBox.Show(this, L("CUDA activé.", "CUDA enabled."), key);
                return;
            }
            await Run(await PreparePython(),WorkerPath,"fetch","-","-",key);
            MessageBox.Show(this,L("Modèle vérifié.", "Model verified."),key);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MessageBox.Show(this,e.Message,key); }
        finally { Finish(); }
    }
    bool ApproveAnalysis(List<Word> before,List<Word> after)
    {
        var box = new StackPanel { Margin = new(20) };
        var dialog = Sheet(L("Comparer la transcription", "Compare transcripts"),box,765);
        void Show(string label,List<Word> words)
        {
            box.Children.Add(Caption($"{label}   ·   {words.Count}",16,"E6B572"));
            box.Children.Add(new TextBox { IsReadOnly=true,Text=string.Join(" ",words.OrderBy(w=>w.inUs).Select(w=>w.text)),Height=114, TextWrapping=TextWrapping.Wrap, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, Padding=new(10) });
        }
        Show(L("Actuelle","Current"),before);
        Show(L("Proposition","Proposed"),after);
        box.Children.Add(Caption(L("Mots verrouillés conservés", "Locked words preserved") + $"   ·   {before.Count(w=>w.locked)}"));
        var actions = new WrapPanel();
        box.Children.Add(actions);
        Btn(actions,L("Conserver l’original", "Keep original"),dialog.Close);
        Btn(actions,L("Appliquer", "Apply"),()=>dialog.DialogResult=true,true);
        return dialog.ShowDialog()==true;
    }
    async void Reanalyze(DialogueLine line)
    {
        if (busy || line.words.All(w=>w.locked)) return;
        if (MessageBox.Show(this,L("Réanalyser cette réplique ? Les composants manquants pourront être téléchargés.", "Reanalyze this line? Missing components may be downloaded."),"OpenDub",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) return;
        Begin();
        try
        {
            var dir=Directory.CreateDirectory(Path.Combine(temp,Guid.NewGuid().ToString("N"))).FullName;
            string clip=Path.Combine(dir,"clip.wav"),json=Path.Combine(dir,"new.json");
            var start=Math.Max(0,line.inUs-350000);
            string Seconds(long us)=>(us/1e6).ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
            await Run(FF,"-v","error","-nostdin","-ss",Seconds(start),"-i",video,"-t",Seconds(line.outUs-start+350000),"-vn","-ac","1","-ar","16000",clip);
            await Run(await PreparePython(),WorkerPath,"clip",clip,json,model.Text);
            var words=JsonSerializer.Deserialize<List<Word>>(File.ReadAllText(json));
            var protectedWords=line.words.Where(w=>w.locked || p.takes.Any(t=>t.cueId==w.id)).ToList();
            var proposals=words.Select(w=>w with { id=Guid.NewGuid().ToString("N"), speaker=line.speaker, inUs=Math.Max(line.inUs,start+w.inUs),outUs=Math.Min(line.outUs,start+w.outUs) })
                .Where(w=>w.outUs>w.inUs && !protectedWords.Any(t=>t.inUs<w.outUs && t.outUs>w.inUs)).ToList();
            if(proposals.Count==0) throw new InvalidDataException(L("Aucun changement proposé.","No changes proposed."));
            if(!protectedWords.Any(w=>w.id==line.id)) proposals[0]=proposals[0] with { id=line.id };
            proposals.AddRange(protectedWords);
            if(!ApproveAnalysis(line.words,proposals))return;
            Remember();
            var previous=line.words.Select(w=>w.id).ToHashSet();
            p.words.RemoveAll(w=>previous.Contains(w.id));
            p.words.AddRange(proposals);
            p.lineStates[line.id]="review";
            Refresh();
            Jump(line.inUs / 1e6);
        }
        catch(OperationCanceledException) { }
        catch(Exception e) { MessageBox.Show(this,e.Message,"OpenDub"); }
        finally { Finish(); }
    }
}
