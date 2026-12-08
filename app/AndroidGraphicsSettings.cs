#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Android.Util;
using D;
using E;
using Microsoft.Xna.Framework;
using O;
using Y;
using Z;
using a.A;
using c;
using d;
using e;
using o;
using y;
using z;

namespace UnrailedAndroidHost
{
    public static class AndroidGraphicsSettings
    {
        private const string Tag = "UnrailedPort";
        private const string KeyMsaa = "android_msaa";
        private const string KeyShadowRes = "android_shadow_res";

        private static int _lastLoggedMsaa = -1;
        private static int _lastLoggedShadow = -1;

        public static void InstallHooks()
        {
            cV.AndroidUiMsaa = 2;
            cV.AndroidApplyGraphicsOverrides = ApplyOverrides;
            zB.AndroidBuildGraphicsMenu = BuildExtraMenu;
            DE.AndroidBuild2DGraphicsMenu = Build2DGraphicsMenu;
        }

        public static void EnsureGraphicsUiTemplate(string contentDir)
        {
            try
            {
                string uiDir = Path.Combine(contentDir, "Ui");
                string path = Path.Combine(uiDir, "graphics.settings.json");
                if (File.Exists(path))
                {
                    string existing = File.ReadAllText(path);
                    if (existing.Contains("AndroidMsaaSelector", StringComparison.Ordinal) &&
                        existing.Contains("AndroidShadowSelector", StringComparison.Ordinal))
                    {
                        return;
                    }
                }

                Directory.CreateDirectory(uiDir);
                const string template = @"[
	[
	""center"",{""AxisMatch"":""None"",""Align"":""CenterV,CenterH"",""Padding"":""0.02;0;0.02;0.005""},
	]
	[]
	[""div:ContentNoLeft"",{""OnFocus"":""SetSwitch:legend:2""},
	 [
		[""macro"",""LabelBox"",""strongE;paddingDiv"",""Quality"",[""QualitySelector:center"",{},[
				[""textL:center;"",""VeryLow""],
				[""textL:center"",""Low""],
				[""textL:center"",""Medium""],
				[""textL:center"",""High""],
				[""textL:center"",""Exquisite""],
				[""div:horiz;center"",{},[[""textL"",""Exquisite""],[""text"","" 2""]]]
			]]
		],
		[""macro"",""LabelBox"",""strongE;paddingDiv"",""Window"",[""WindowSelector:center"",{},[
				[""textL:center"",""Fullscreen""],
				[""textL:center"",""Windowed""],
				[""textL:center"",""BorderlessWindowed""],
			]]
		],
		[""macro"",""LabelBox"",""strongE;paddingDiv"",""Window"",[""ResolutionSelector:center"",{},[
			[""for"",""res"",""Resolutions"",[""text:center"",""%res""]]
			]]
		],
		[""div:strongE;paddingDiv"",{},[
			[""for"",""lbl"",""AndroidMsaaLabel"",[""text"",""%lbl""]],
			[""AndroidMsaaSelector:center"",{},[
				[""for"",""opt"",""AndroidMsaaOptions"",[""text:center"",""%opt""]]
			]]
		]],
		[""div:strongE;paddingDiv"",{},[
			[""for"",""lbl"",""AndroidShadowLabel"",[""text"",""%lbl""]],
			[""AndroidShadowSelector:center"",{},[
				[""for"",""opt"",""AndroidShadowOptions"",[""text:center"",""%opt""]]
			]]
		]]
	 ]
	]
]";
                File.WriteAllText(path, template);
                Log.Info(Tag, "Updated Content/Ui/graphics.settings.json with MSAA & Shadow selectors");
            }
            catch (Exception ex)
            {
                Log.Warn(Tag, $"EnsureGraphicsUiTemplate error: {ex.Message}");
            }
        }

        private static void Build2DGraphicsMenu(object deObj, object qrObj)
        {
            if (qrObj is not Dd qr) return;

            bool isRu = Dx.a() == Dx.LanguageID.Russian;
            qr.A("AndroidMsaaLabel", new List<string[]>
            {
                new[] { isRu ? "Сглаживание (MSAA)" : "Anti-Aliasing (MSAA)" }
            });
            qr.A("AndroidMsaaOptions", new List<string[]>
            {
                new[] { isRu ? "Выкл (0x)" : "Off (0x)" },
                new[] { "2x" },
                new[] { "4x" }
            });
            qr.A("AndroidShadowLabel", new List<string[]>
            {
                new[] { isRu ? "Качество теней" : "Shadow Quality" }
            });
            qr.A("AndroidShadowOptions", new List<string[]>
            {
                new[] { isRu ? "Выкл" : "Off" },
                new[] { "512x512" },
                new[] { "1024x1024" },
                new[] { "2048x2048" },
                new[] { "4096x4096" }
            });

            int[] msaaVals = { 0, 2, 4 };
            qr.A("AndroidMsaaSelector", (List<string> _) =>
            {
                int initIdx = Array.IndexOf(msaaVals, ReadMsaaSetting());
                if (initIdx < 0) initIdx = 1;
                var sel = new yX(initIdx);
                sel.xz = (YI.A)Delegate.Combine(sel.xz, new YI.A(__ =>
                {
                    int idx = sel.b();
                    if (idx < 0 || idx >= msaaVals.Length) return;
                    int val = msaaVals[idx];
                    try
                    {
                        Du.A()?.k()?.a(KeyMsaa, val);
                        var cv = Du.A()?.G();
                        if (cv != null)
                        {
                            cv.A(cv.k(), true);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(Tag, $"2D SetMsaa({val}) error: {ex.Message}");
                    }
                }));
                return sel;
            });

            int[] shadowVals = { 0, 512, 1024, 2048, 4096 };
            qr.A("AndroidShadowSelector", (List<string> _) =>
            {
                int initIdx = Array.IndexOf(shadowVals, ReadShadowSetting());
                if (initIdx < 0) initIdx = 3;
                var sel = new yX(initIdx);
                sel.xz = (YI.A)Delegate.Combine(sel.xz, new YI.A(__ =>
                {
                    int idx = sel.b();
                    if (idx < 0 || idx >= shadowVals.Length) return;
                    int val = shadowVals[idx];
                    try
                    {
                        Du.A()?.k()?.a(KeyShadowRes, val);
                        var cv = Du.A()?.G();
                        if (cv != null)
                        {
                            cv.A(cv.k(), true);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warn(Tag, $"2D SetShadowRes({val}) error: {ex.Message}");
                    }
                }));
                return sel;
            });
        }

        private static int ClampMsaa(int v)
        {
            if (v <= 0) return 0;
            if (v <= 2) return 2;
            return 4;
        }

        private static int ClampShadowRes(int v)
        {
            if (v <= 0) return 0;
            if (v <= 512) return 512;
            if (v <= 1024) return 1024;
            if (v <= 2048) return 2048;
            return 4096;
        }

        private static int ReadMsaaSetting()
        {
            try
            {
                var store = Du.A()?.k();
                if (store != null)
                {
                    return ClampMsaa(store.A(KeyMsaa, 2));
                }
            }
            catch { }
            return 2;
        }

        private static int ReadShadowSetting()
        {
            try
            {
                var store = Du.A()?.k();
                if (store != null)
                {
                    return ClampShadowRes(store.A(KeyShadowRes, 2048));
                }
            }
            catch { }
            return 2048;
        }

        private static void ApplyOverrides(object cvObj)
        {
            if (cvObj is not cV cv) return;

            int msaa = ReadMsaaSetting();
            int shadowRes = ReadShadowSetting();

            cv.oQ = msaa;
            bool uiChanged = cV.AndroidUiMsaa != msaa;
            cV.AndroidUiMsaa = msaa;
            if (uiChanged)
            {
                try { cv.b()?.a(); } catch { }
            }

            if (shadowRes <= 0)
            {
                cv.Py = false;
            }
            else
            {
                cv.Py = true;
                cv.PB = shadowRes;
                cv.Pb = shadowRes;
            }

            if (_lastLoggedMsaa != msaa || _lastLoggedShadow != shadowRes)
            {
                _lastLoggedMsaa = msaa;
                _lastLoggedShadow = shadowRes;
                Log.Info(Tag, $"Applied graphics settings: MSAA={msaa}x, Shadows={(shadowRes <= 0 ? "Off" : shadowRes + "x" + shadowRes)}");
            }
        }

        private static string FormatMsaaLabel(int v, bool isRu)
        {
            string title = isRu ? "Сглаживание:\n" : "MSAA:\n";
            string val = v <= 0 ? (isRu ? "Выкл" : "Off") : $"{v}x";
            return title + val;
        }

        private static string FormatShadowLabel(int v, bool isRu)
        {
            string title = isRu ? "Тени:\n" : "Shadows:\n";
            string val = v <= 0 ? (isRu ? "Выкл" : "Off") : $"{v}x{v}";
            return title + val;
        }

        private static void BuildExtraMenu(object zbObj, object odObj)
        {
            if (zbObj is not YZ screen) return;

            bool isRu = Dx.a() == Dx.LanguageID.Russian;
            int curMsaa = ReadMsaaSetting();
            int curShadow = ReadShadowSetting();

            var od2 = new od();
            od2.BnB = 0.5f;
            od2.A(od2.c() + new Vector3(8f, 0f, 0f));

            aAU? btnMsaa = null;
            btnMsaa = new aAU(
                Dx.ID.None,
                FormatMsaaLabel(curMsaa, isRu),
                (ES _, aAy _) =>
                {
                    OT? dlg = null;
                    Action<int> pick = val =>
                    {
                        dlg?.g();
                        try
                        {
                            Du.A()?.k()?.a(KeyMsaa, val);
                            var cv = Du.A()?.G();
                            if (cv != null)
                            {
                                cv.A(cv.k(), true);
                            }
                            btnMsaa?.A(Dx.ID.None, FormatMsaaLabel(val, isRu));
                        }
                        catch (Exception ex)
                        {
                            Log.Warn(Tag, $"SetMsaa({val}) error: {ex.Message}");
                        }
                    };

                    var items = new List<EJ>
                    {
                        Ej.A(isRu ? "Выкл (0x)" : "Off (0x)", () => pick(0)),
                        Ej.A("2x", () => pick(2)),
                        Ej.A("4x", () => pick(4))
                    };
                    dlg = Ej.A(isRu ? "Сглаживание (MSAA)" : "MSAA", items, null);
                });
            btnMsaa.b(2.5f);
            od2.A((eY)btnMsaa);

            aAU? btnShadows = null;
            btnShadows = new aAU(
                Dx.ID.None,
                FormatShadowLabel(curShadow, isRu),
                (ES _, aAy _) =>
                {
                    OT? dlg = null;
                    Action<int> pick = val =>
                    {
                        dlg?.g();
                        try
                        {
                            Du.A()?.k()?.a(KeyShadowRes, val);
                            var cv = Du.A()?.G();
                            if (cv != null)
                            {
                                cv.A(cv.k(), true);
                            }
                            btnShadows?.A(Dx.ID.None, FormatShadowLabel(val, isRu));
                        }
                        catch (Exception ex)
                        {
                            Log.Warn(Tag, $"SetShadowRes({val}) error: {ex.Message}");
                        }
                    };

                    var items = new List<EJ>
                    {
                        Ej.A(isRu ? "Выкл" : "Off", () => pick(0)),
                        Ej.A("512x512", () => pick(512)),
                        Ej.A("1024x1024", () => pick(1024)),
                        Ej.A("2048x2048", () => pick(2048)),
                        Ej.A("4096x4096", () => pick(4096))
                    };
                    dlg = Ej.A(isRu ? "Качество теней" : "Shadows", items, null);
                });
            btnShadows.b(2.5f);
            od2.A((eY)btnShadows);

            od2.A(screen);
        }
    }
}
