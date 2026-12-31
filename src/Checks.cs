using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// No live app access, no input events and no tray icon when running checks.
internal static class Checks
{
    public static int Run(bool preview)
    {
        string[] cn={"轻度","标准","深度","极高","Max","Ultra"};
        for (int b=0;b<6;b++) {
            string value="GPT-6.3 Astra "+cn[b]+"，第 "+(b+1)+" 项，共 6 项。";
            if (PassiveSkin.ParseBand(value)!=b) return 1;
            if (PassiveSkin.ParseBand(value.Replace("6.3","6.2"))!=-1) return 2;
            if (PassiveSkin.ParseBand("GPT-6.3 Astra "+PassiveSkin.Efforts[b]+", "+(b+1)+" of 7")!=b) return 3;
        }
        if (PassiveSkin.ParseBand("GPT-6.3 Astra Ultra, 3 of 6")!=-1) return 4;
        for (int count=2;count<=9;count++) {
            var map=new Scale(count);
            for (int i=0;i<11;i++) {
                if (map.Stage(map.Dots[i])!=i) return 5;
                if (count==6 && map.Band(i)!=i/2) return 6;
                for (int h=18;h<=80;h+=2) {
                    var rail=new Rectangle(-310,900,(int)Math.Round(h*9.6),h);
                    foreach (double inset in new[]{h*13.0/28,h*14.0/32}) {
                        Rectangle area=Scale.Place(rail,inset,true);
                        int x=(int)Math.Round(area.Left+area.Width*(42+492*map.Dots[i])/576);
                        if (map.Stage(Scale.Fraction(rail,x,inset))!=i) return 7;
                        double native=rail.Left+inset+(rail.Width-2*inset)*map.Band(i)/(count-1);
                        double shown=area.Left+area.Width*(42+492.0*map.Band(i)/(count-1))/576;
                        if (Math.Abs(native-shown)>1.1) return 8;
                    }
                }
            }
            for (int j=0;j<=10000;j++) {
                double x=j/10000.0;
                if (map.Band(map.Stage(x))!=(int)Math.Floor(x*(count-1)+.5)) return 9;
            }
            for (int j=0;j<count;j++) {
                int band,total;
                if (!ZCodeAdapter.TryIndex(0,count-1,1,j,out band,out total) || band!=j || total!=count) return 10;
            }
        }
        using (var theme=DialTheme.BuiltIn()) {
            var six=new Scale(6);
            for (int n=0;n<44;n++) {
                int stage=n%11;
                bool compact=n>=22;
                theme.Jade=n/11%2==1;
                using (var f=theme.Render(stage,cn[stage/2],six.Dots[stage],six.Dots,compact))
                    if (f.Width!=576 || f.Height!=(compact?76:496)) return 11;
            }
            if (preview) {
                using (var hero=new Bitmap(1504,448))
                using (var g=Graphics.FromImage(hero)) {
                    g.Clear(Color.FromArgb(10,13,21));
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    int column=0;
                    foreach(int stage in new[]{0,5,10}) {
                        theme.Jade=stage==5;
                        using (var f=theme.Render(stage,PassiveSkin.Efforts[stage/2],six.Dots[stage],six.Dots,false))
                            g.DrawImage(f,20+column++*494,20,475,409);
                    }
                    hero.Save("docs/preview.png",ImageFormat.Png);
                }
                using (var custom=DialTheme.FromFile("assets/theme.json"))
                    if (custom.Stages[10]!=theme.Stages[10]) return 12;
            }
        }
        return 0;
    }
}
