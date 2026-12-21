using BepInEx.Configuration;
using UnityEngine;

namespace RenderX
{
    internal sealed class MenuOptions
    {
        public readonly ConfigEntry<string> Language;
        public readonly ConfigEntry<int> Mode, Compact, Detailed, X, Y, Opacity, Size;
        public MenuOptions(ConfigFile config)
        {
            Language=config.Bind("Menu","Language","Auto","Auto, zh or en");
            Mode=config.Bind("Overlay","Mode",1,"1 compact, 2 detailed. Visibility follows OFXR.");
            Compact=config.Bind("Overlay","Compact",15,"Metric bits 0 through 11");
            Detailed=config.Bind("Overlay","Detailed",4095,"Metric bits 0 through 11");
            Opacity=config.Bind("Overlay","BackgroundOpacity",80,"Background opacity in percent (0 to 100). Text stays opaque.");
            Size=config.Bind("Overlay","Size",100,"Overlay size in percent (60 to 150)");
            X=config.Bind("Overlay","X",0,"Horizontal offset in millimetres");
            Y=config.Bind("Overlay","Y",-60,"Vertical offset in millimetres");
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern ushort GetUserDefaultUILanguage();
        // Unity's Mono can return the invariant UI culture on a localized Windows install.
        private readonly bool systemChinese=(GetUserDefaultUILanguage() & 0x3ff)==4;
        public bool Chinese => Language.Value=="zh" || (Language.Value!="en" &&
            systemChinese);
        public bool Full => Mode.Value==2;
        public ConfigEntry<int> Metrics => Full?Detailed:Compact;
        public int Mask => (Metrics.Value & 4095)==0 ? (Full?4095:15) : Metrics.Value & 4095;
        public int Preview(OfxrClient api, int row, int value) =>
            api.Meter(Mask,Chinese,Mathf.Clamp(X.Value,-600,600),Mathf.Clamp(Y.Value,-300,600),
                      row==0?value:Mathf.Clamp(Opacity.Value,0,100),row==1?value:Mathf.Clamp(Size.Value,60,150));
        public int Apply(OfxrClient api) => api.Meter(Mask,Chinese,Mathf.Clamp(X.Value,-600,600),Mathf.Clamp(Y.Value,-300,600),Mathf.Clamp(Opacity.Value,0,100),Mathf.Clamp(Size.Value,60,150));
    }
}
