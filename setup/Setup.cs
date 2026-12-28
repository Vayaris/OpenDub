using System;
using System.IO;
using System.IO.Compression;
using System.Globalization;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Drawing;
using System.Threading.Tasks;
using System.Diagnostics;
class Setup : Form {
 static bool fr=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="fr";
 static string L(string a,string b){return fr?a:b;}
 static string name="OpenDub-V1-win-x64";
 static string package=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".zip");
 static string Install(string folder) {
    var target=Path.Combine(folder,name);
    if(Directory.Exists(target)||File.Exists(target))throw new IOException(L("Dossier existant. Choisissez un autre emplacement.","Folder exists. Choose a different location."));
    var tmp=Path.Combine(folder,"OD-"+Guid.NewGuid().ToString("N"));
    using(var file=File.OpenRead(package))
    using(var sha=SHA256.Create()){
       if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=Package.Hash)throw new IOException("SHA-256");
       file.Position=0;
       Directory.CreateDirectory(tmp);
       using(var archive=new ZipArchive(file,ZipArchiveMode.Read)){
          foreach(var item in archive.Entries){
             var dest=Path.GetFullPath(Path.Combine(tmp,item.FullName));
             if(!dest.StartsWith(tmp+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
             Directory.CreateDirectory(Path.GetDirectoryName(dest));
             using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write))
             using(var input=item.Open())input.CopyTo(output);
          }
       }
    }
    if(!File.Exists(Path.Combine(tmp,"OpenDub.exe")))throw new InvalidDataException();
    Directory.Move(tmp,target);
    return target;
 }
 bool installing;
 public Setup(){
    Text="OpenDub   /   1.0.0 Preview 1";
    ClientSize=new Size(570,250);StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
    BackColor=Color.FromArgb(36,35,32);ForeColor=Color.FloralWhite;Font=new Font("Segoe UI",10);
    var heading=new Label{Text=L("Installer OpenDub","Install OpenDub"),Left=22,Top=18,Width=510,Height=40,Font=new Font("Segoe UI",17,FontStyle.Bold)};
    var desc=new Label{Text=L("Édition locale • modèles séparés. Gardez le ZIP à côté de cet assistant. Le dossier de destination doit être accessible en écriture.","Local edition • models downloaded separately. Keep the ZIP next to this installer. Choose a writable location."),Left=24,Top=66,Width=510,Height=60};
    var path=new TextBox{Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),Left=25,Top=128,Width=450,ReadOnly=true};
    var browse=new Button{Text="…",Left=485,Top=126,Width=55,Height=30,FlatStyle=FlatStyle.Flat};
    browse.Click+=delegate{using(var pick=new FolderBrowserDialog()){if(pick.ShowDialog()==DialogResult.OK)path.Text=pick.SelectedPath;}};
    var btn=new Button{Text=L("Installer","Install"),BackColor=Color.FromArgb(230,181,114),ForeColor=Color.Black,Left=25,Top=185,Width=515,Height=40,FlatStyle=FlatStyle.Flat};
    btn.Click+=async delegate{
       try{
          var folder=path.Text;installing=true;btn.Enabled=browse.Enabled=false;btn.Text=L("Vérification et extraction…","Verifying and extracting…");
          var target=await Task.Run(()=>Install(folder));installing=false;
          Process.Start("explorer.exe","\""+target+"\"");Close();
       }catch(Exception e){MessageBox.Show(e.Message,"OpenDub");}
       finally{installing=false;btn.Enabled=browse.Enabled=true;btn.Text=L("Installer","Install");}
    };
    FormClosing+=delegate(object sender,FormClosingEventArgs e){if(installing)e.Cancel=true;};
    Controls.AddRange(new Control[]{heading,desc,path,browse,btn});
 }
 [STAThread]static int Main(string[] args){
    if(args.Length==1&&args[0]=="--test"){
       try{Install(Directory.GetCurrentDirectory());return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
    Application.EnableVisualStyles();Application.Run(new Setup());return 0;
 }
}
