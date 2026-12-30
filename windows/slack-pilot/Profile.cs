using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Drawing;

namespace DotDesk.Pilot
{
    internal sealed class Grant
    {
        public string Client, Peer, Self, Team, Room, Access, Refresh;
        public long Expires;
    }

    // Separate from the original link-only application. No chat text on disk.
    internal sealed partial class Profile
    {
        readonly string root;
        internal Habits ReadRoutine()
        {
            try{
                string path=Path.Combine(root,"routine.json");
                if(File.Exists(path) && new FileInfo(path).Length<=16384)return Habits.Parse(File.ReadAllBytes(path));
            }catch(Exception){}
            return new Habits();
        }
        internal void WriteRoutine(Habits h){Commit(Path.Combine(root,"routine.json"),h.Bytes());}
        internal int ReadKey()
        {
            try{
                string file=Path.Combine(root,"key.bin");
                if(File.Exists(file) && new FileInfo(file).Length==1){
                    int k=File.ReadAllBytes(file)[0];if(k<=78)return k;
                }
            }catch(Exception){}
            return 24;
        }
        internal void WriteKey(int key){Commit(Path.Combine(root,"key.bin"),new byte[]{(byte)key});}
        string Account { get { return Path.Combine(root,"session.dpapi"); } }
        string OptionsFile { get {return Path.Combine(root,"options.bin");} }
        internal Preferences ReadPrefs()
        {
            try {
                if(File.Exists(OptionsFile) && new FileInfo(OptionsFile).Length==2)
                    return Preferences.Parse(File.ReadAllBytes(OptionsFile));
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return new Preferences();
        }
        internal void WritePrefs(Preferences value) { Commit(OptionsFile,value.Pack()); }
        // Keep older builds' two-byte options compatible when rolling back.
        string PetTopFile {get{return Path.Combine(root,"pet-top.bin");}}
        internal bool PetTop(){
            try{return !File.Exists(PetTopFile) || new FileInfo(PetTopFile).Length!=1 || File.ReadAllBytes(PetTopFile)[0]!=0;}
            catch{return true;}
        }
        internal void SavePetTop(bool value){Commit(PetTopFile,new[]{value?(byte)1:(byte)0});}
        string PinFile { get {return Path.Combine(root,"pin.bin");} }
        internal bool ReadPin()
        {
            try {
                if(!File.Exists(PinFile) || new FileInfo(PinFile).Length!=1) return false;
                byte[] bytes=File.ReadAllBytes(PinFile);
                return bytes.Length==1 && bytes[0]==1;
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            return false;
        }
        internal void WritePin(bool value) { Commit(PinFile,new byte[]{(byte)(value?1:0)}); }
        string Display { get { return Path.Combine(root,"display.bin"); } }
        internal bool Saved { get { return File.Exists(Account); } }
        internal Profile(string path) { root=path; }
        internal static Profile Local()
        {
            return new Profile(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),"DotDeskSlack"));
        }

        void Commit(string path,byte[] payload)
        {
            Directory.CreateDirectory(root);
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    f.Write(payload,0,payload.Length);
                    f.Flush(true);
                }
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        internal void Save(Grant data)
        {
            byte[] clear=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data));
            try { Commit(Account,ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser)); }
            finally { Array.Clear(clear,0,clear.Length); }
        }
        internal Grant Load()
        {
            if(new FileInfo(Account).Length>65536) throw new InvalidDataException();
            var clear=ProtectedData.Unprotect(File.ReadAllBytes(Account),null,DataProtectionScope.CurrentUser);
            try { return new JavaScriptSerializer().Deserialize<Grant>(Encoding.UTF8.GetString(clear)); }
            finally { Array.Clear(clear,0,clear.Length); }
        }
        internal bool Forget()
        {
            try { if(Saved) File.Delete(Account); return !Saved; }
            catch { return false; }
        }
        internal Point? ReadDisplay(out int width)
        {
            width=100;
            try
            {
                if(File.Exists(Display) && new FileInfo(Display).Length==12)
                {
                    var bytes=File.ReadAllBytes(Display);
                    int value=BitConverter.ToInt32(bytes,0);
                    if(value==76 || value==100 || value==150) width=value;
                    return new Point(BitConverter.ToInt32(bytes,4),BitConverter.ToInt32(bytes,8));
                }
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            return null;
        }
        internal void WriteDisplay(int width,Point location)
        {
            var bytes=new byte[12];
            Buffer.BlockCopy(new[]{width,location.X,location.Y},0,bytes,0,12);
            try { Commit(Display,bytes); }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
        }
    }
    // The existing preferences and album files are flat JSON objects of public scalar fields.
    // Avoid starting the ASP.NET serializer in the resident process. OAuth still uses its original codec.
    internal sealed class FlatSettings
    {
        readonly string s;
        int pos;
        FlatSettings(string json){s=json;}
        void Space(){while(pos<s.Length && " \t\r\n".IndexOf(s[pos])>=0)pos++;}
        bool Take(char c){Space();if(pos>=s.Length || s[pos]!=c)return false;pos++;return true;}
        void Need(char c){if(!Take(c))throw new InvalidDataException();}
        string Quoted(){
            Need('"');
            var value=new StringBuilder();
            while(pos<s.Length){
                char ch=s[pos++];
                if(ch=='"')return value.ToString();
                if(ch<32)throw new InvalidDataException();
                if(ch=='\\'){
                    if(pos==s.Length)throw new InvalidDataException();
                    var code=s[pos++];
                    if(code=='u'){
                        ch=(char)Convert.ToUInt16(s.Substring(pos,4),16);pos+=4;
                    }else{
                        int i="\"\\/bfnrt".IndexOf(code);
                        if(i<0)throw new InvalidDataException();
                        ch="\"\\/\b\f\n\r\t"[i];
                    }
                }
                value.Append(ch);
            }
            throw new InvalidDataException();
        }
        object Scalar(){
            Space();
            if(pos<s.Length && s[pos]=='"')return Quoted();
            int start=pos;
            while(pos<s.Length && ",} \t\n\r".IndexOf(s[pos])<0)pos++;
            string item=s.Substring(start,pos-start);
            if(item=="true")return true;if(item=="false")return false;
            int x;
            if(!int.TryParse(item,System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out x))throw new InvalidDataException();
            return x;
        }
        internal static T Decode<T>(string json) where T:class,new(){
            var r=new FlatSettings(json);var value=new T();
            r.Need('{');
            if(!r.Take('}')){
                do{
                    var key=r.Quoted();r.Need(':');var v=r.Scalar();
                    var field=typeof(T).GetField(key,System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance);
                    if(field!=null){
                        if(v.GetType()!=field.FieldType)throw new InvalidDataException();
                        field.SetValue(value,v);
                    }
                }while(r.Take(','));
                r.Need('}');
            }
            r.Space();if(r.pos!=json.Length)throw new InvalidDataException();
            return value;
        }
        internal static byte[] Encode(object value){
            var b=new StringBuilder("{");
            foreach(var f in value.GetType().GetFields(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance)){
                if(b.Length>1)b.Append(',');
                b.Append('"').Append(f.Name).Append("\":");
                object item=f.GetValue(value);
                if(item is bool)b.Append((bool)item?"true":"false");
                else if(item is int)b.Append(((int)item).ToString(System.Globalization.CultureInfo.InvariantCulture));
                else if(item is string){
                    b.Append('"');
                    foreach(char c in (string)item){
                        if(c<32 || c=='\\' || c=='"')b.Append("\\u").Append(((int)c).ToString("x4"));
                        else b.Append(c);
                    }
                    b.Append('"');
                }else throw new InvalidDataException();
            }
            return Encoding.UTF8.GetBytes(b.Append('}').ToString());
        }
    }
}
