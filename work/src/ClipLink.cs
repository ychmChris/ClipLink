using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ClipLink {
    public class Query {
        public string token, seen, id, text, wifiSsid;
        public bool wifiRoute;
    }
    public class SyncReply {
        public string rev, text, network;
    }

    public class ConnectionNetwork {
        IPAddress lastAddress;
        DateTime refreshAt;
        string kind, ssid;

        [DllImport("wlanapi.dll")] static extern uint WlanOpenHandle(uint version,IntPtr reserved,out uint negotiated,out IntPtr handle);
        [DllImport("wlanapi.dll")] static extern uint WlanQueryInterface(IntPtr handle,ref Guid id,int opcode,IntPtr reserved,out int size,out IntPtr data,IntPtr type);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr data);
        [DllImport("wlanapi.dll")] static extern uint WlanCloseHandle(IntPtr handle,IntPtr reserved);
        static string ReadSsid(string interfaceId) {
            Guid id; IntPtr handle; uint negotiated;
            if(!Guid.TryParse(interfaceId,out id) || WlanOpenHandle(2,IntPtr.Zero,out negotiated,out handle)!=0) return null;
            try {
                int size; IntPtr data;
                const int currentConnection=7;
                if(WlanQueryInterface(handle,ref id,currentConnection,IntPtr.Zero,out size,out data,IntPtr.Zero)!=0) return null;
                try {
                    // WLAN_CONNECTION_ATTRIBUTES starts with two DWORDs and WCHAR strProfileName[256].
                    const int ssidOffset=8+256*2;
                    if(size<ssidOffset+36 || Marshal.ReadInt32(data)!=1) return null;
                    int length=Marshal.ReadInt32(data,ssidOffset);
                    if(length<1 || length>32) return null;
                    var bytes=new byte[length];
                    Marshal.Copy(IntPtr.Add(data,ssidOffset+4),bytes,0,length);
                    return Convert.ToBase64String(bytes);
                } finally {WlanFreeMemory(data);}
            } finally {WlanCloseHandle(handle,IntPtr.Zero);}
        }
        static string Name(string encoded) {
            if(String.IsNullOrEmpty(encoded) || encoded.Length>44) return null;
            try {
                var bytes=Convert.FromBase64String(encoded);
                if(bytes.Length==0 || bytes.Length>32) return null;
                string value=new UTF8Encoding(false,true).GetString(bytes);
                return value.Any(c=>Char.IsControl(c) || Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format ||
                    c=='\u2028' || c=='\u2029')?BitConverter.ToString(bytes):value;
            } catch(FormatException){return null;} catch(DecoderFallbackException){return "SSID "+encoded;}
        }
        public static string Describe(string kind,string windowsSsid,Query mac) {
            if(kind=="tailscale") return "Tailscale";
            if(kind!="wifi") return kind=="ethernet"?"以太网 · Windows":"网络连接";
            string windows=Name(windowsSsid), peer=mac.wifiRoute?Name(mac.wifiSsid):null;
            if(windows!=null && peer!=null && windowsSsid==mac.wifiSsid) return "同一 Wi-Fi · "+windows;
            if(windows!=null && peer!=null) return "不同 Wi-Fi · Windows："+windows+" / Mac："+peer;
            if(windows!=null) return "Windows Wi-Fi · "+windows;
            if(peer!=null) return "Mac Wi-Fi · "+peer;
            return "Wi-Fi · 网络名称不可用";
        }
        public string For(IPAddress address,Query mac) {
            if(!address.Equals(lastAddress) || DateTime.UtcNow>=refreshAt) {
                lastAddress=address; refreshAt=DateTime.UtcNow.AddSeconds(5);
                kind=null; ssid=null;
                try {
                    var nic=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n=>n.OperationalStatus==OperationalStatus.Up &&
                        n.GetIPProperties().UnicastAddresses.Any(a=>a.Address.Equals(address)));
                    if(nic!=null) {
                        if(nic.Description.IndexOf("Tailscale",StringComparison.OrdinalIgnoreCase)>=0 ||
                            String.Equals(nic.Name,"Tailscale",StringComparison.OrdinalIgnoreCase)) kind="tailscale";
                        else if(nic.NetworkInterfaceType==NetworkInterfaceType.Wireless80211) {
                            kind="wifi"; ssid=ReadSsid(nic.Id);
                        } else if(nic.NetworkInterfaceType==NetworkInterfaceType.Ethernet) kind="ethernet";
                    }
                } catch(Exception){ /* Metadata is optional; clipboard traffic can continue. */ }
            }
            return Describe(kind,ssid,mac);
        }
    }

    public class Identity : IDisposable {
        public X509Certificate2 Certificate;
        public string Token, Pin;
        static byte[] Der(byte tag, params byte[][] chunks) {
            var contents = chunks.SelectMany(x => x).ToArray();
            var length = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(contents.Length)).SkipWhile(x => x == 0).ToArray();
            var header = contents.Length < 128 ? new byte[]{tag,(byte)contents.Length} :
                new byte[]{tag,(byte)(128 + length.Length)}.Concat(length).ToArray();
            return header.Concat(contents).ToArray();
        }
        public static Identity Load(string directory) {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory,"identity.bin");
            byte[] pfx;
            byte[] secret = new byte[32];
            if (File.Exists(path)) {
                byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
                Buffer.BlockCopy(data,0,secret,0,32);
                pfx = data.Skip(32).ToArray();
            } else {
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(secret);
                using (var key = RSA.Create()) {
                    key.KeySize = 2048;
                    var req = new CertificateRequest("CN=ClipLink",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                    using (var cert = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1),DateTimeOffset.Now.AddYears(5)))
                        pfx = cert.Export(X509ContentType.Pfx);
                }
                string temp = Path.Combine(directory,Guid.NewGuid()+".tmp");
                File.WriteAllBytes(temp,ProtectedData.Protect(secret.Concat(pfx).ToArray(),null,DataProtectionScope.CurrentUser));
                File.Move(temp,path);
            }
            var result = new Identity();
            // Schannel on Windows needs a persisted private-key container.
            result.Certificate = new X509Certificate2(pfx,(string)null,X509KeyStorageFlags.UserKeySet);
            result.Pin=PublicPin(result.Certificate);
            result.Token = Convert.ToBase64String(secret);
            return result;
        }
        public static string PublicPin(X509Certificate certificate) {
            byte[] algorithm = {0x30,0x0d,0x06,0x09,0x2a,0x86,0x48,0x86,0xf7,0x0d,0x01,0x01,0x01,0x05,0x00};
            using(var hash=SHA256.Create())
                return "sha256//"+Convert.ToBase64String(hash.ComputeHash(Der(0x30,algorithm,Der(3,new byte[]{0},certificate.GetPublicKey()))));
        }
        public void Dispose(){ Certificate.Dispose(); }
    }

    public static class Wire {
        public const int Port=48371, Limit=1048576;
        public static JavaScriptSerializer Json(){return new JavaScriptSerializer { MaxJsonLength=Limit*7 };}
        static int Length(Stream stream) {
            var data=new List<byte>();
            while(data.Count < 8192) {
                int b=stream.ReadByte();
                if(b<0) throw new EndOfStreamException();
                data.Add((byte)b);
                int n=data.Count;
                if(n>=4 && data[n-4]==13 && data[n-3]==10 && data[n-2]==13 && b==10) break;
            }
            string[] lines=Encoding.ASCII.GetString(data.ToArray()).Split(new[]{"\r\n"},StringSplitOptions.None);
            if(data.Count>=8192 || lines[0]!="POST /sync HTTP/1.1") throw new InvalidDataException();
            string header=lines.Single(x=>x.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase));
            int count;
            if(!int.TryParse(header.Substring(15),out count)||count<=0||count>Limit*6+2048) throw new InvalidDataException();
            return count;
        }
        public static void Serve(TcpClient client,Identity identity,Func<Query,object> sync) {
            using(client) using(var tls=new SslStream(client.GetStream())) {
                client.ReceiveTimeout=5000; client.SendTimeout=5000;
                tls.AuthenticateAsServer(identity.Certificate,false,SslProtocols.Tls12,false);
                byte[] bytes=new byte[Length(tls)];
                for(int i=0;i<bytes.Length;) {
                    int n=tls.Read(bytes,i,bytes.Length-i);
                    if(n==0) throw new EndOfStreamException();
                    i+=n;
                }
                var json=Json();
                Query q=json.Deserialize<Query>(Encoding.UTF8.GetString(bytes));
                string status="200 OK", body="{}";
                if(q==null || q.token!=identity.Token) status="403 Forbidden";
                else if(q.text!=null && (q.text.IndexOf('\0')>=0 || Encoding.UTF8.GetByteCount(q.text)>Limit || String.IsNullOrEmpty(q.id))) status="400 Bad Request";
                else body=json.Serialize(sync(q));
                byte[] payload=Encoding.UTF8.GetBytes(body);
                byte[] header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "+payload.Length+"\r\n\r\n");
                tls.Write(header,0,header.Length); tls.Write(payload,0,payload.Length);
            }
        }
    }

    public class Pair {
        static Pair() { ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12; }
        public string host,pin,token;
        public int port;
        public static Pair Read(string path) {
            if(new FileInfo(path).Length>16384) throw new InvalidDataException("文件过大");
            var p=Wire.Json().Deserialize<Pair>(File.ReadAllText(path));
            IPAddress address;
            if(p==null || !IPAddress.TryParse(p.host,out address) || address.AddressFamily!=AddressFamily.InterNetwork ||
                address.ToString()!=p.host || p.port!=Wire.Port || p.pin==null || !p.pin.StartsWith("sha256//") ||
                Convert.FromBase64String(p.pin.Substring(8)).Length!=32 || p.token==null ||
                Convert.FromBase64String(p.token).Length!=32) throw new InvalidDataException("请选择另一台电脑导出的配对文件。");
            return p;
        }
        public SyncReply Exchange(Query q) {
            var request=(HttpWebRequest)WebRequest.Create("https://"+host+":"+port+"/sync");
            request.Method="POST"; request.Proxy=null; request.AllowAutoRedirect=false;
            request.Timeout=5000; request.ReadWriteTimeout=5000; request.KeepAlive=false;
            request.ServicePoint.Expect100Continue=false;
            request.ServerCertificateValidationCallback=(sender,cert,chain,errors)=>cert!=null && Identity.PublicPin(cert)==pin;
            q.token=token;
            var body=Encoding.UTF8.GetBytes(Wire.Json().Serialize(q));
            request.ContentLength=body.Length;
            using(var output=request.GetRequestStream()) output.Write(body,0,body.Length);
            using(var response=request.GetResponse())
            using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)) {
                if(response.ContentLength<0 || response.ContentLength>Wire.Limit*7) throw new InvalidDataException();
                var reply=Wire.Json().Deserialize<SyncReply>(reader.ReadToEnd());
                if(reply==null || String.IsNullOrEmpty(reply.rev) || (reply.text!=null &&
                    (reply.text.Contains("\0") || Encoding.UTF8.GetByteCount(reply.text)>Wire.Limit))) throw new InvalidDataException();
                return reply;
            }
        }
    }
    public class Guest {
        readonly Func<uint> version;
        readonly Func<string> read;
        readonly Action<string> write;
        uint sequence;
        Query pending=new Query();
        public Guest(Func<uint> version,Func<string> read,Action<string> write) {
            this.version=version; this.read=read; this.write=write;
        }
        public Query Prepare() {
            uint now=version();
            if(pending.seen!=null && sequence!=now) {
                string value=read();
                if(now!=version()) throw new IOException();
                pending=new Query{seen=pending.seen};
                if(value!=null && Encoding.UTF8.GetByteCount(value)<=Wire.Limit) {
                    pending.id=Guid.NewGuid().ToString("N"); pending.text=value;
                }
            }
            sequence=now; return pending;
        }
        public void Accept(SyncReply reply) {
            if(reply.text!=null && version()==sequence) {
                write(reply.text); sequence=version();
            }
            pending=new Query{seen=reply.rev};
        }
    }
    public class SyncState {
        readonly Func<uint> version;
        readonly Func<string> read;
        readonly Action<string> write;
        uint sequence;
        string revision=Guid.NewGuid().ToString("N"), current, lastId;
        public SyncState(Func<uint> version, Func<string> read, Action<string> write) {
            this.version=version; this.read=read; this.write=write; sequence=version();
        }
        public object Sync(Query q) {
            uint now=version();
            if(now!=sequence) {
                string value=read();
                if(version()!=now) throw new IOException("Clipboard changed");
                current=value!=null && Encoding.UTF8.GetByteCount(value)<=Wire.Limit?value:null;
                sequence=now; revision=Guid.NewGuid().ToString("N");
            }
            if(q.text!=null && q.id!=lastId) {
                write(q.text);
                sequence=version(); revision=Guid.NewGuid().ToString("N");
                current=q.text; lastId=q.id;
            }
            return new SyncReply {rev=revision,text=q.seen!=null && q.seen!=revision && !(q.text!=null && q.text==current)?current:null};
        }
    }
    class ActionButton : Button {
        public ActionButton() {
            FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            int w=Width-1, h=Height-1;
            Color fill=Enabled?(ClientRectangle.Contains(PointToClient(MousePosition))?Color.FromArgb(94,81,146):Color.FromArgb(69,59,115)):Color.Gray;
            using(var shadow=new SolidBrush(Color.FromArgb(38,35,68))) g.FillRectangle(shadow,3,3,w-2,h-2);
            using(var brush=new SolidBrush(fill)) g.FillRectangle(brush,0,0,w-3,h-3);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(14,0,w-50,h),Color.White,
                TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
            int x=w-24,y=h/2;
            using(var brush=new SolidBrush(Color.FromArgb(255,233,170))) {
                for(int row=-2;row<=2;row++) g.FillRectangle(brush,x-4,y+row*3,9-Math.Abs(row)*3,3);
            }
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(6,6,w-12,h-12),Color.White,Color.Transparent);
        }
    }
    // Keep Win32's keyboard, popup, selection and accessibility behavior.
    class PixelAddressPicker : ComboBox {
        static readonly Color Plum=Color.FromArgb(69,59,115), Ink=Color.FromArgb(44,40,72);
        static readonly Color Paper=Color.FromArgb(255,251,239), Lilac=Color.FromArgb(224,215,235);
        int selectionOnOpen;
        // Five pixels wide, seven rows per digit. A dot uses a shorter advance.
        static readonly string[][] Digits={
            new[]{"01110","10001","10011","10101","11001","10001","01110"},
            new[]{"00100","01100","00100","00100","00100","00100","01110"},
            new[]{"01110","10001","00001","00010","00100","01000","11111"},
            new[]{"11110","00001","00001","01110","00001","00001","11110"},
            new[]{"00010","00110","01010","10010","11111","00010","00010"},
            new[]{"11111","10000","10000","11110","00001","00001","11110"},
            new[]{"01110","10000","10000","11110","10001","10001","01110"},
            new[]{"11111","00001","00010","00100","01000","01000","01000"},
            new[]{"01110","10001","10001","01110","10001","10001","01110"},
            new[]{"01110","10001","10001","01111","00001","00001","01110"}
        };
        public PixelAddressPicker() {
            DropDownStyle=ComboBoxStyle.DropDownList; DrawMode=DrawMode.OwnerDrawFixed;
            ItemHeight=36; FlatStyle=FlatStyle.Flat; BackColor=Paper;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        static void DrawAddress(Graphics g,string value,int x,int center,int px,Color color) {
            int y=center-7*px/2;
            using(var brush=new SolidBrush(color)) foreach(char ch in value) {
                if(ch=='.') { g.FillRectangle(brush,x,y+6*px,px,px); x+=3*px; continue; }
                if(ch<'0' || ch>'9') continue;
                var glyph=Digits[ch-'0'];
                for(int row=0;row<7;row++) for(int col=0;col<5;col++)
                    if(glyph[row][col]=='1') g.FillRectangle(brush,x+col*px,y+row*px,px,px);
                x+=6*px;
            }
        }
        protected override void OnDrawItem(DrawItemEventArgs e) {
            if(e.Index<0) return;
            bool active=(e.State&DrawItemState.Selected)!=0;
            int px=Math.Max(2,(int)Math.Round(e.Graphics.DpiX/48));
            using(var brush=new SolidBrush(active?Plum:Paper)) e.Graphics.FillRectangle(brush,e.Bounds);
            int cy=e.Bounds.Top+e.Bounds.Height/2;
            if(active) using(var marker=new SolidBrush(Color.FromArgb(162,235,204))) {
                for(int i=-2;i<=2;i++) e.Graphics.FillRectangle(marker,e.Bounds.X+5*px,cy+i*px,(3-Math.Abs(i))*px,px);
            }
            DrawAddress(e.Graphics,GetItemText(Items[e.Index]),e.Bounds.X+13*px,cy,px,active?Color.White:Ink);
            base.OnDrawItem(e);
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics; int px=Math.Max(2,(int)Math.Round(g.DpiX/48)),w=Width,h=Height,cy=(h-px)/2;
            g.Clear(Parent==null?Paper:Parent.BackColor);
            using(var shadow=new SolidBrush(Color.FromArgb(182,169,199))) g.FillRectangle(shadow,px,px,w-px,h-px);
            using(var border=new SolidBrush(Focused?Plum:Ink)) g.FillRectangle(border,0,0,w-px,h-px);
            using(var paper=new SolidBrush(Paper)) g.FillRectangle(paper,px,px,w-3*px,h-3*px);
            int key=w-19*px;
            using(var lilac=new SolidBrush(Lilac)) g.FillRectangle(lilac,key,px,w-key-2*px,h-3*px);
            using(var brush=new SolidBrush(Plum)) {
                g.FillRectangle(brush,key-px,px,px,h-3*px);
                for(int row=0;row<3;row++) {
                    int y=DroppedDown?cy+(1-row)*px:cy+(row-1)*px;
                    g.FillRectangle(brush,key+(5+row)*px,y,(5-2*row)*px,px);
                }
                // Miniature network port at the left edge of the field.
                g.FillRectangle(brush,6*px,cy-3*px,9*px,5*px);
                g.FillRectangle(brush,9*px,cy+2*px,3*px,2*px);
                using(var light=new SolidBrush(Color.FromArgb(173,238,208)))
                    for(int i=0;i<3;i++) g.FillRectangle(light,(7+2*i)*px,cy-2*px,px,2*px);
            }
            DrawAddress(g,Text,20*px,cy,px,Ink);
            if(Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g,new Rectangle(2*px,2*px,key-4*px,h-5*px),Plum,Paper);
        }
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
        protected override void OnDropDown(EventArgs e){selectionOnOpen=SelectedIndex;base.OnDropDown(e);Invalidate();}
        protected override void OnKeyDown(KeyEventArgs e) {
            if(e.KeyCode==Keys.Escape && DroppedDown) {
                DroppedDown=false; SelectedIndex=selectionOnOpen; e.SuppressKeyPress=true;
            }
            base.OnKeyDown(e);
        }
        protected override void OnDropDownClosed(EventArgs e){base.OnDropDownClosed(e);Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    }
    class Window : Form {
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        readonly PixelAddressPicker addresses=new PixelAddressPicker();
        readonly Label status=new Label();
        readonly Label description=new Label();
        Identity identity;
        TcpListener listener;
        SyncState state;
        Pair joined;
        string joinMessage;
        static string ReadText() {
            var data=Clipboard.GetDataObject();
            return data==null?null:data.GetData(DataFormats.UnicodeText,true) as string;
        }
        static void WriteText(string value) {
            if(value.Length==0) Clipboard.Clear(); else Clipboard.SetText(value,TextDataFormat.UnicodeText);
        }
        async void Join(Pair peer) {
            joined=peer;
            if(listener!=null) listener.Stop();
            listener=null; state=null; listenError=null; contact=DateTime.MinValue;
            addresses.Enabled=false; primary.Enabled=false;
            joinMessage="正在连接 "+peer.host; RefreshStatus();
            var guest=new Guest(GetClipboardSequenceNumber,ReadText,WriteText);
            while(joined==peer) {
                int wait=750;
                try {
                    Query q=guest.Prepare();
                    var reply=await System.Threading.Tasks.Task.Run(()=>peer.Exchange(q));
                    if(joined!=peer) return;
                    guest.Accept(reply);
                    network=reply.network??peer.host; contact=DateTime.Now; joinMessage=null;
                } catch(Exception err) {
                    if(joined!=peer) return;
                    var web=err as WebException;
                    bool auth=web!=null && (web.Status==WebExceptionStatus.TrustFailure || web.Response!=null);
                    if(web!=null && web.Response!=null) web.Response.Close();
                    joinMessage=auth?"配对验证失败，请重新导入文件。":"请检查对方是否在线，正在重试。";
                    contact=DateTime.MinValue; wait=2000;
                }
                RefreshStatus();
                await System.Threading.Tasks.Task.Delay(wait);
            }
        }
        DateTime contact;
        readonly ConnectionNetwork connectionNetwork=new ConnectionNetwork();
        string network;
        string listenError;
        readonly ActionButton primary=new ActionButton();
        readonly PictureBox scene=new PictureBox();
        readonly Bitmap[] frames=new Bitmap[15];
        int animTick;
        void AnimateScene() {
            bool live=(DateTime.Now-contact).TotalSeconds<6;
            int frame=live?2+animTick%12:listenError!=null || contact!=DateTime.MinValue?14:(animTick/6)%2;
            if(scene.Image!=frames[frame]) scene.Image=frames[frame];
            animTick=(animTick+1)%12;
        }
        object Sync(Query q,string activeNetwork) {
            var reply=(SyncReply)state.Sync(q);
            network=activeNetwork; reply.network=network; contact=DateTime.Now; return reply;
        }
        static IEnumerable<string> Addresses() {
            return NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==OperationalStatus.Up && x.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .OrderBy(x=>x.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?0:1)
                .SelectMany(x=>x.GetIPProperties().UnicastAddresses).Where(x=>x.Address.AddressFamily==AddressFamily.InterNetwork)
                .Select(x=>x.Address.ToString()).Distinct();
        }
        static Color Ink=Color.FromArgb(44,40,72), Muted=Color.FromArgb(91,82,107);
        static Label Caption(Control parent,string text,Rectangle bounds,float size,Color color,bool bold=false) {
            var label=new Label {Text=text,Bounds=bounds,ForeColor=color,BackColor=Color.Transparent,
                TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
            parent.Controls.Add(label); return label;
        }
        void RefreshStatus() {
            bool live=(DateTime.Now-contact).TotalSeconds<6;
            if(joined!=null && !live) {
                status.Text="正在连接"; status.ForeColor=Color.White;
                description.Text=joinMessage??"正在等待对方响应。"; return;
            }
            if(listenError!=null) {
                status.Text="等待启动"; status.ForeColor=Color.FromArgb(252,216,165);
                description.Text=listenError; return;
            }
            status.Text=live?"已连接":contact==DateTime.MinValue?"等待连接":"等待重连";
            status.ForeColor=live?Color.FromArgb(158,239,208):Color.White;
            description.Text=live?network:
                contact==DateTime.MinValue?"导出配对文件，或导入另一台电脑的文件。":"请保持两台设备在线，连接将自动恢复。";
        }
        public Window() {
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            Text="ClipLink"; Font=new Font("Microsoft YaHei UI",10); ClientSize=new Size(672,454);
            Icon=Icon.ExtractAssociatedIcon(typeof(Window).Assembly.Location);
            BackColor=Color.FromArgb(249,245,237);
            FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
            var hero=new Panel {Bounds=new Rectangle(0,0,672,252),BackColor=Ink,BackgroundImageLayout=ImageLayout.Stretch};
            using(var stream=typeof(Window).Assembly.GetManifestResourceStream("hero.png"))
            using(var img=Image.FromStream(stream)) hero.BackgroundImage=new Bitmap(img);
            Controls.Add(hero);
            using(var stream=typeof(Window).Assembly.GetManifestResourceStream("pixel-frames.png"))
            using(var atlas=new Bitmap(stream)) {
                int height=atlas.Height/frames.Length;
                for(int i=0;i<frames.Length;i++) frames[i]=atlas.Clone(new Rectangle(0,i*height,atlas.Width,height),atlas.PixelFormat);
            }
            scene.Bounds=new Rectangle(376,80,280,146);
            scene.SizeMode=PictureBoxSizeMode.StretchImage; hero.Controls.Add(scene);
            AnimateScene();
            var platform=Caption(hero,"Windows",new Rectangle(512,15,128,32),10,Color.FromArgb(235,218,223));
            platform.Font=new Font("Consolas",11);
            platform.TextAlign=ContentAlignment.MiddleRight;
            Caption(hero,"剪贴板同步",new Rectangle(32,78,240,24),10,Color.FromArgb(255,221,168));
            status.BackColor=Color.Transparent;
            status.SetBounds(28,104,348,72); status.Font=new Font(Font.FontFamily,34,FontStyle.Bold);
            status.TextAlign=ContentAlignment.MiddleLeft; hero.Controls.Add(status);
            description.BackColor=Color.Transparent;
            description.SetBounds(32,176,341,62); description.Font=new Font(Font.FontFamily,11);
            description.AutoEllipsis=true; description.UseMnemonic=false;
            description.ForeColor=Color.FromArgb(208,220,231); hero.Controls.Add(description);
            RefreshStatus();
            Caption(this,"设备配对",new Rectangle(32,269,220,36),16,Ink,true);
            var hint=Caption(this,"创建配对时，选择另一台电脑可以访问的地址。",new Rectangle(33,306,570,24),10,Muted);
            var import=new ActionButton{Text="导入配对文件",Bounds=new Rectangle(408,263,232,40)};
            Controls.Add(import);
            addresses.SetBounds(32,342,342,44);
            addresses.AccessibleName="Windows 配对地址"; addresses.Font=new Font("Consolas",13);
            addresses.Items.AddRange(Addresses().ToArray()); if(addresses.Items.Count>0) addresses.SelectedIndex=0;
            Controls.Add(addresses);
            primary.Text="导出配对文件"; primary.Bounds=new Rectangle(408,341,232,45);
            primary.Enabled=addresses.Items.Count>0; Controls.Add(primary);
            Controls.Add(new Panel {Bounds=new Rectangle(32,401,608,2),BackColor=Color.FromArgb(218,205,222)});
            var note=Caption(this,primary.Enabled?"关闭窗口即可停止共享。":"请连接网络后重新打开 ClipLink。",new Rectangle(32,409,600,32),9,Muted);
            primary.Click+=(s,e)=> {
                if(listenError!=null){StartListening();return;}
                using(var d=new SaveFileDialog {FileName="ClipLink-pair.json",Filter="配对文件 (*.json)|*.json"})
                    if(d.ShowDialog()==DialogResult.OK) try {
                        File.WriteAllText(d.FileName,Wire.Json().Serialize(new {host=addresses.Text,port=Wire.Port,pin=identity.Pin,token=identity.Token}),new UTF8Encoding(false));
                        note.Text="配对文件已导出，请在另一台电脑上打开。";
                    } catch(Exception err) { MessageBox.Show(err.Message); }
            };
            import.Click+=(s,e)=>{
                using(var file=new OpenFileDialog{Filter="配对文件 (*.json)|*.json"}) {
                    if(file.ShowDialog()!=DialogResult.OK) return;
                    try {
                        var pair=Pair.Read(file.FileName);
                        if(pair.pin==identity.Pin || Addresses().Contains(pair.host) || IPAddress.IsLoopback(IPAddress.Parse(pair.host)))
                            throw new InvalidDataException("请选择另一台电脑导出的配对文件。");
                        if((DateTime.Now-contact).TotalSeconds<6 && MessageBox.Show("断开当前配对并切换设备？","ClipLink",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
                        hint.Text="对方地址："+pair.host;
                        note.Text="已切换为加入模式。重新打开程序可创建配对。";
                        import.Text="更换配对文件"; Join(pair);
                    } catch(Exception err){MessageBox.Show(err.Message,"无法导入配对文件");}
                }
            };
            state=new SyncState(GetClipboardSequenceNumber,ReadText,WriteText);
            Shown+=(s,e)=> {
                try {identity=Identity.Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ClipLink"));}
                catch(Exception err){MessageBox.Show(err.Message,"无法加载设备身份"); Close(); return;}
                StartListening();
            };
            var timer=new System.Windows.Forms.Timer{Interval=180};
            timer.Tick+=(s,e)=>{RefreshStatus(); if(WindowState!=FormWindowState.Minimized) AnimateScene();};
            timer.Start(); FormClosed+=(s,e)=>{
                joined=null; timer.Dispose(); scene.Image=null; foreach(var frame in frames) frame.Dispose();
                if(listener!=null) listener.Stop();
            };
        }
        void StartListening(IPEndPoint endpoint=null) {
                var active=new TcpListener(endpoint ?? new IPEndPoint(IPAddress.Any,Wire.Port));
                try {active.ExclusiveAddressUse=true; active.Start();} catch(SocketException err){
                    active.Stop();
                    listenError=err.SocketErrorCode==SocketError.AddressAlreadyInUse?
                        "端口 48371 正在使用。请关闭占用它的程序，再点击重试。":"监听失败："+err.Message;
                    primary.Text="重试监听"; primary.Enabled=true; RefreshStatus(); return;
                }
                listener=active; listenError=null; primary.Text="导出配对文件"; primary.Enabled=addresses.Items.Count>0; RefreshStatus();
                var thread=new Thread(()=> {
                    while(true) {
                        TcpClient socket;
                        try { socket=active.AcceptTcpClient(); } catch(SocketException){return;} catch(ObjectDisposedException){return;}
                        try {
                            var local=((IPEndPoint)socket.Client.LocalEndPoint).Address;
                            Wire.Serve(socket,identity,q=>Invoke(new Func<Query,string,object>(Sync),q,connectionNetwork.For(local,q)));
                        } catch(Exception){socket.Close();}
                    }
                }); thread.IsBackground=true; thread.Start();
        }
        [STAThread] static void Main() {
            Application.EnableVisualStyles();
            try {Application.Run(new Window());} catch(Exception ex){MessageBox.Show(ex.Message,"ClipLink 启动失败");}
        }
    }
}
