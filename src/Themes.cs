using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// <summary>A local sprite sheet and its presentation. Native effort values come from the application.</summary>
public sealed class DialTheme : IDisposable
{
    private const int Count = 11;
    private const int Tile = 384;
    private const int PngLimit = 16 * 1024 * 1024;
    private readonly string[] names;
    private readonly Bitmap[] portraits = new Bitmap[Count];
    private Bitmap atlas;
    public string Name { get; private set; }
    public string[] Stages { get { return (string[])names.Clone(); } }
    public bool Jade { get; set; }

    private DialTheme(string title, string[] stages, Bitmap image)
    {
        Name = title;
        names = stages;
        atlas = image;
    }

    public static DialTheme BuiltIn()
    {
        using (var stream = typeof(DialTheme).Assembly.GetManifestResourceStream("cultivation.png"))
        {
            if (stream == null) throw new InvalidDataException("缺少内置主题图集 cultivation.png。");
            return new DialTheme("灵狐修仙", new[] {
                "炼气", "筑基", "金丹", "元婴", "化神", "炼虚", "合体", "大乘", "渡劫", "真仙", "道祖"
            }, Decode(stream));
        }
    }

    // Local files only. Reject links, UNC paths, alternate data streams and directory traversal in image.
    private static string LocalFile(string path, string extension)
    {
        if (String.IsNullOrWhiteSpace(path) || path.TrimStart().StartsWith(@"\\") || path.StartsWith("//"))
            throw new InvalidDataException("请从本地文件夹打开主题。");
        string full = Path.GetFullPath(path);
        if (!Regex.IsMatch(full, @"^[A-Za-z]:\\") || full.IndexOf(':', 2) >= 0 ||
            !String.Equals(Path.GetExtension(full), extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("主题文件路径或扩展名无效。");
        DriveType type = new DriveInfo(Path.GetPathRoot(full)).DriveType;
        if (type != DriveType.Fixed && type != DriveType.Removable && type != DriveType.Ram)
            throw new InvalidDataException("请将主题复制到本地磁盘再导入。");
        var directories = new Stack<string>();
        for (string p = full; p != null; p = Path.GetDirectoryName(p)) directories.Push(p);
        foreach (string p in directories)
            if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("请将主题放在不含链接的本地文件夹中。");
        return full;
    }

    private static string TextField(object value, int limit)
    {
        string s = value as string;
        if (s == null || s.Trim().Length == 0 || s.Length > limit ||
            Regex.IsMatch(s, @"[\p{C}\p{Zl}\p{Zp}&]"))
            throw new InvalidDataException("主题名或境界名为空、过长或含特殊字符。");
        return s.Trim();
    }

    public static DialTheme FromFile(string manifestPath)
    {
        string file = LocalFile(manifestPath, ".json");
        string json;
        using (var input = File.OpenRead(file))
        {
            if (input.Length > 16384) throw new InvalidDataException("主题说明不能超过 16 KiB。");
            using (var reader = new StreamReader(input, new UTF8Encoding(false, true), false))
                json = reader.ReadToEnd().TrimStart('\uFEFF');
        }
        var parser = new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 5 };
        var data = parser.DeserializeObject(json) as IDictionary<string, object>;
        if (data == null || data.Count != 3 || !data.ContainsKey("name") ||
            !data.ContainsKey("stages") || !data.ContainsKey("image"))
            throw new InvalidDataException("主题说明需要且仅支持 name、stages 和 image 三个字段。");
        string title = TextField(data["name"], 32);
        var stages = data["stages"] as IList;
        if (stages == null || stages.Count != Count)
            throw new InvalidDataException("请按顺序填写 11 个境界名。");
        var labels = new string[Count];
        for (int i = 0; i < Count; i++) labels[i] = TextField(stages[i], 8);
        string image = data["image"] as string;
        if (image == null || !Regex.IsMatch(image, @"\A[\p{L}\p{Nd}_-][\p{L}\p{Nd} _.-]{0,100}\.[Pp][Nn][Gg]\z") ||
            Regex.IsMatch(image, @"^(?:con|prn|aux|nul|com[0-9]|lpt[0-9]) *\.", RegexOptions.IgnoreCase))
            throw new InvalidDataException("image 只能填写同一目录下的 PNG 文件名。");
        string full = LocalFile(Path.Combine(Path.GetDirectoryName(file), image), ".png");
        using (var input = File.OpenRead(full)) return new DialTheme(title, labels, Decode(input));
    }

    private static uint Read32(byte[] b, int i)
    {
        return ((uint)b[i] << 24) | ((uint)b[i+1] << 16) | ((uint)b[i+2] << 8) | b[i+3];
    }

    private static Bitmap Decode(Stream stream)
    {
        if (stream.Length > PngLimit || stream.Length < 33) throw new InvalidDataException("PNG 无效或超过 16 MiB。");
        var b = new byte[24];
        if (stream.Read(b, 0, b.Length) != b.Length || Read32(b, 0) != 0x89504E47 ||
            Read32(b, 4) != 0x0D0A1A0A || Read32(b, 8) != 13 || Read32(b, 12) != 0x49484452)
            throw new InvalidDataException("图集需要 PNG 文件。");
        uint w = Read32(b, 16), h = Read32(b, 20);
        if (w < 512 || h < 384 || w > 4096 || h > 3072 || w < h || w * 3 > h * 5)
            throw new InvalidDataException("图集应为 4 列 3 行，建议尺寸 2048 × 1536。");
        stream.Position = 0;
        using (var img = Image.FromStream(stream, false, true))
        {
            if (img.RawFormat.Guid != ImageFormat.Png.Guid || img.Width != w || img.Height != h)
                throw new InvalidDataException("无法读取 PNG 图集。");
            return new Bitmap(img);
        }
    }

    // Fade the tile perimeter once to keep differently coloured custom artwork seamless.
    private Bitmap Portrait(int i)
    {
        if (portraits[i] != null) return portraits[i];
        var tile = new Bitmap(Tile, Tile, PixelFormat.Format32bppPArgb);
        try
        {
            float w = atlas.Width / 4f, h = atlas.Height / 3f;
            using (var g = Graphics.FromImage(tile))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(atlas, new Rectangle(0, 0, Tile, Tile),
                    i%4 * w + 2, i/4 * h + 2, w-4, h-4, GraphicsUnit.Pixel);
            }
            var bits = tile.LockBits(new Rectangle(0,0,Tile,Tile), ImageLockMode.ReadWrite, tile.PixelFormat);
            try
            {
                var buffer = new byte[bits.Stride*Tile];
                Marshal.Copy(bits.Scan0, buffer, 0, buffer.Length);
                for (int y=0; y<Tile; y++)
                {
                    int vertical = Math.Min(Math.Min(y*22,(Tile-1-y)*5),255);
                    for (int x=0; x<Tile; x++)
                    {
                        int alpha = Math.Min(vertical, Math.Min(x,Tile-1-x)*5);
                        int k = y*bits.Stride + x*4;
                        // Let the sky show through the dark matte around the figure.
                        // Preserve the unmodified facial details and transparent artwork.
                        int edge = Math.Max(92-y, Math.Abs(x-Tile/2)-65);
                        if (edge>0 && buffer[k+3]==255)
                        {
                            int light = Math.Max(buffer[k],Math.Max(buffer[k+1],buffer[k+2]));
                            int fade = Math.Max(0,255-Math.Max(0,light-16)*5);
                            alpha = alpha*(255-Math.Min(255,edge*5)*fade/255)/255;
                        }
                        if (alpha==255) continue;
                        for(int c=k;c<k+4;c++) buffer[c]=(byte)((buffer[c]*alpha+127)/255);
                    }
                }
                Marshal.Copy(buffer,0,bits.Scan0,buffer.Length);
            }
            finally { tile.UnlockBits(bits); }
            return portraits[i]=tile;
        }
        catch { tile.Dispose(); throw; }
    }

    private static GraphicsPath Border(float inset, float height, float diameter)
    {
        float r=576-inset-diameter, b=height-inset-diameter;
        var path = new GraphicsPath();
        path.AddArc(inset,inset,diameter,diameter,180,90);
        path.AddArc(r,inset,diameter,diameter,270,90);
        path.AddArc(r,b,diameter,diameter,0,90);
        path.AddArc(inset,b,diameter,diameter,90,90);
        path.CloseFigure();
        return path;
    }

    private static void Glow(Graphics g, float x, float y, float w, float h, Color color)
    {
        using (var shape = new GraphicsPath())
        {
            shape.AddEllipse(x-w/2,y-h/2,w,h);
            using (var brush = new PathGradientBrush(shape))
            {
                brush.CenterPoint=new PointF(x,y);
                brush.CenterColor=color;
                brush.SurroundColors=new[]{Color.FromArgb(0,color)};
                g.FillPath(brush,shape);
            }
        }
    }

    private static void Diamond(Graphics g, float x, float y, float size, Brush fill, Pen stroke)
    {
        var points=new[]{new PointF(x,y-size),new PointF(x+size,y),
            new PointF(x,y+size),new PointF(x-size,y)};
        if(fill!=null)g.FillPolygon(fill,points);
        if(stroke!=null)g.DrawPolygon(stroke,points);
    }

    private static void Text(Graphics g, string text, string family, float size, FontStyle style,
        Brush ink, RectangleF box, StringAlignment align)
    {
        using(var fmt=new StringFormat{
            Alignment=align, LineAlignment=StringAlignment.Center,
            FormatFlags=StringFormatFlags.NoWrap, Trimming=StringTrimming.EllipsisCharacter})
        using(var probe=new Font(family,size,style,GraphicsUnit.Pixel))
        {
            float width=g.MeasureString(text,probe,Int32.MaxValue,fmt).Width;
            float px=Math.Max(15,Math.Min(size,box.Width*size/Math.Max(1,width)));
            using(var font=new Font(family,px,style,GraphicsUnit.Pixel))
                g.DrawString(text,font,ink,box,fmt);
        }
    }

    private void Scene(Graphics g, int i, string label, Color gold, Color accent)
    {
        Glow(g,288,254,710,561,Color.FromArgb(42,accent));
        using (var arc=new Pen(Color.FromArgb(92,gold),1.3f))
        using (var faint=new Pen(Color.FromArgb(45,accent),1.5f))
        using (var small=new SolidBrush(Color.FromArgb(184,gold)))
        {
            foreach(int a in new[]{-37,143})
            {
                g.DrawArc(arc,81,45,414,414,a,74);
                g.DrawArc(faint,72,36,432,432,a+11,52);
            }
            var stars=new Random(910+i);
            for(int n=0;n<68;n++)
            {
                float x=stars.Next(17,155);
                float y=stars.Next(69,410);
                float r=n%9==0?3f:1.15f;
                Diamond(g,n%2==0?x:576-x,y,r,small,null);
            }
            foreach(int x in new[]{81,495})
            {
                Glow(g,x,252,70,70,Color.FromArgb(94,accent));
                Diamond(g,x,252,10,null,arc);
                Diamond(g,x,252,4,small,null);
            }
        }
        g.DrawImageUnscaled(Portrait(i),96,57);
        using(var ink=new LinearGradientBrush(new Rectangle(0,10,576,49),Color.FromArgb(255,250,226),gold,90f))
        using(var color=new SolidBrush(accent))
        using(var cream=new SolidBrush(Color.FromArgb(248,232,201)))
        using(var muted=new SolidBrush(Color.FromArgb(174,178,180)))
        using(var line=new Pen(Color.FromArgb(115,gold),1.5f))
        {
            Text(g,(i+1).ToString("00",CultureInfo.InvariantCulture),"Segoe UI",26,FontStyle.Bold,cream,
                new RectangleF(22,5,42,56),StringAlignment.Near);
            Text(g,"/ 11","Segoe UI",21,FontStyle.Regular,muted,new RectangleF(66,7,52,56),StringAlignment.Near);
            Text(g,label,"Segoe UI",23,FontStyle.Bold,color,new RectangleF(422,5,132,56),StringAlignment.Far);
            if(names[i].Length<=3)
            {
                g.DrawLine(line,157,33,201,33);
                g.DrawLine(line,375,33,419,33);
                Diamond(g,202,33,4.5f,cream,null);
                Diamond(g,374,33,4.5f,cream,null);
            }
            Text(g,names[i],"KaiTi",43,FontStyle.Bold,ink,new RectangleF(190,8,196,60),StringAlignment.Center);
        }
    }

    private void Rail(Graphics g, int i, float center, float fraction, double[] stops, Color gold, Color accent)
    {
        float thumb=42+492*fraction;
        using(var outline=new Pen(Color.FromArgb(127,gold),17){StartCap=LineCap.Round,EndCap=LineCap.Round})
        using(var dark=new Pen(Color.FromArgb(21,27,34),14){StartCap=LineCap.Round,EndCap=LineCap.Round})
        using(var track=new LinearGradientBrush(new PointF(42,0),new PointF(534,0),
            Color.FromArgb(108,203,244),gold))
        using(var tip=new SolidBrush(Color.FromArgb(255,246,215)))
        using(var dim=new SolidBrush(Color.FromArgb(20,27,31)))
        using(var edge=new Pen(Color.FromArgb(215,gold),1.8f))
        {
            g.DrawLine(outline,42,center,534,center);
            g.DrawLine(dark,42,center,534,center);
            track.InterpolationColors=new ColorBlend{
                Colors=new[]{Color.FromArgb(92,177,242),Color.FromArgb(106,226,206),accent,gold},
                Positions=new[]{0f,.39f,.72f,1f}};
            using(var pen=new Pen(track,10){StartCap=LineCap.Round,EndCap=LineCap.Round})
                if(thumb>42)g.DrawLine(pen,42,center,thumb,center);
            for(int n=0;n<stops.Length;n++)
            {
                float x=42+492*(float)stops[n];
                bool lit=x<=thumb;
                Diamond(g,x,center,lit?4f:5.5f,lit?tip:dim,lit?null:edge);
                if(stops.Length==Count && n==i && Math.Abs(x-thumb)>19){
                    Glow(g,x,center+21,30,27,Color.FromArgb(160,accent));
                    Diamond(g,x,center+21,5,tip,null);
                }
            }
            Glow(g,thumb,center,86,86,Color.FromArgb(165,accent));
            g.FillEllipse(dim,thumb-31,center-31,62,62);
            using(var circle=new GraphicsPath())
            {
                circle.AddEllipse(thumb-27,center-27,54,54);
                var state=g.Save();
                g.SetClip(circle,CombineMode.Intersect);
                g.DrawImage(Portrait(i),new RectangleF(thumb-28,center-28,56,56),
                    new RectangleF(65,16,254,254),GraphicsUnit.Pixel);
                g.Restore(state);
            }
            using(var bezel=new LinearGradientBrush(new RectangleF(thumb-32,center-32,64,64),
                Color.FromArgb(255,251,213),gold,110f))
            using(var ring=new Pen(bezel,3.4f))
                g.DrawEllipse(ring,thumb-28,center-28,56,56);
        }
    }

    /// <summary>Return a caller-owned bitmap. Positions and thumbFraction are normalized to [0, 1].</summary>
    public Bitmap Render(int stageIndex,string nativeLabel,double thumbFraction,double[] positions,bool compact)
    {
        if(atlas==null)throw new ObjectDisposedException("DialTheme");
        if(stageIndex<0 || stageIndex>=Count)throw new ArgumentOutOfRangeException("stageIndex");
        if(!(thumbFraction>=0 && thumbFraction<=1))throw new ArgumentOutOfRangeException("thumbFraction");
        if(positions==null || positions.Length<1 || positions.Length>32)throw new ArgumentException("无效的刻度。","positions");
        foreach(double x in positions)if(!(x>=0 && x<=1))throw new ArgumentException("刻度超出范围。","positions");
        int height=compact?76:496;
        var output=new Bitmap(576,height,PixelFormat.Format32bppPArgb);
        Color gold=Jade?Color.FromArgb(150,232,210):Color.FromArgb(240,182,96);
        Color accent=Jade?Color.FromArgb(116,231,220):Color.FromArgb(255,211,135);
        try
        {
            using(var g=Graphics.FromImage(output))
            using(var background=new LinearGradientBrush(new Rectangle(0,0,576,height),
                Jade?Color.FromArgb(13,38,41):Color.FromArgb(37,29,30),Color.FromArgb(10,13,21),86f))
            using(var frame=Border(1,height,compact?44:48))
            using(var line=new Pen(Color.FromArgb(116,gold),2))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.FillPath(background,frame);
                var state=g.Save();
                g.SetClip(frame);
                if(!compact)Scene(g,stageIndex,nativeLabel??"",gold,accent);
                Rail(g,stageIndex,compact?38:453,(float)thumbFraction,positions,gold,accent);
                g.Restore(state);
                g.DrawPath(line,frame);
            }
            return output;
        }
        catch { output.Dispose(); throw; }
    }

    public void Dispose()
    {
        if(atlas==null)return;
        foreach(Bitmap frame in portraits)if(frame!=null)frame.Dispose();
        atlas.Dispose();
        atlas=null;
    }
}
