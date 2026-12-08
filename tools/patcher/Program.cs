using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

string srcUnrailed = @"C:\Mobile Ports\unrailed-android\extracted\UnrailedGame.unpacked.dll";
string srcRoot = @"C:\Program Files\Epic Games\Unrailed\newRoot";
string dstDir = @"C:\Mobile Ports\unrailed-android\app\libs_managed";
Directory.CreateDirectory(dstDir);

int ftGlyphOffset = args.Length > 0 ? int.Parse(args[0]) : 152;
Console.WriteLine($"Using FreeType FT_FaceRec->glyph offset = {ftGlyphOffset}");

// ---------------------------------------------------------------------------
// 1. Patch FNA.dll -> FNA.android.dll
// ---------------------------------------------------------------------------
{
    var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(srcRoot);
    using var fnaMod = ModuleDefinition.ReadModule(
        Path.Combine(srcRoot, "FNA.dll"),
        new ReaderParameters { AssemblyResolver = resolver });

    var fnaPlat = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.SDL2_FNAPlatform");
    var getEnv = fnaMod.ImportReference(typeof(Environment).GetMethod("GetEnvironmentVariable", new[] { typeof(string) })!);

    // Patch GetBaseDirectory() -> return UNRAILED_CONTENT_ROOT ?? "."
    var getBaseDir = fnaPlat.Methods.First(m => m.Name == "GetBaseDirectory");
    ReplaceWithEnvString(fnaMod, getBaseDir, getEnv, "UNRAILED_CONTENT_ROOT", ".");
    Console.WriteLine("Patched FNA: SDL2_FNAPlatform.GetBaseDirectory");

    // Patch GetStorageRoot() -> return UNRAILED_SAVE_ROOT ?? "."
    var getStorageRoot = fnaPlat.Methods.First(m => m.Name == "GetStorageRoot");
    ReplaceWithEnvString(fnaMod, getStorageRoot, getEnv, "UNRAILED_SAVE_ROOT", ".");
    Console.WriteLine("Patched FNA: SDL2_FNAPlatform.GetStorageRoot");

    // Patch GetDriveInfo(string) -> return null
    var getDriveInfo = fnaPlat.Methods.First(m => m.Name == "GetDriveInfo");
    ReplaceWithReturnNull(getDriveInfo);
    Console.WriteLine("Patched FNA: SDL2_FNAPlatform.GetDriveInfo");

    // Also guard SDL2_FNAPlatform.INTERNAL_SetIcon (avoid loading Windows icon/bmp errors)
    var setIcon = fnaPlat.Methods.FirstOrDefault(m => m.Name == "INTERNAL_SetIcon");
    if (setIcon != null)
    {
        ReplaceWithVoidReturn(setIcon);
        Console.WriteLine("Patched FNA: SDL2_FNAPlatform.INTERNAL_SetIcon");
    }

    // Add universal aspect-matched scaled display modes for Android (MediaTek/Qualcomm/Exynos/etc.)
    // because SDL2 Android only exposes the single panel resolution via SDL_GetNumDisplayModes.
    InjectAndroidScaledDisplayModes(fnaMod, fnaPlat);
    Console.WriteLine("Patched FNA: SDL2_FNAPlatform.GetGraphicsAdapters (universal scaled resolutions)");

    // Fix OpenGL ES glDrawRangeElements(0, -1) rejection on ARM Mali / Adreno when Unrailed passes numVertices=0!
    PatchFnaDrawIndexedPrimitivesRange(fnaMod);
    Console.WriteLine("Patched FNA: GraphicsDevice.DrawIndexedPrimitives (valid numVertices range on GLES)");

    // Universal optimization 4: Eliminate sub-ms Thread.Sleep(0) CPU spin-wait in Game.Tick()
    PatchFnaGameTickSleep(fnaMod);
    Console.WriteLine("Patched FNA: Game.Tick() (clamp Thread.Sleep >= 1ms)");

    // Universal optimization 2b: Invalidate depth/stencil attachments on TBDR GPUs when leaving a RenderTarget
    PatchFnaInvalidateDepthOnRtSwitch(fnaMod);
    Console.WriteLine("Patched FNA: OpenGLDevice.SetRenderTargets (TBDR depth/stencil invalidate)");

    // Keep networking alive while backgrounded: suppress Draw/EGL calls cleanly when paused
    PatchFnaBackgroundBeginDraw(fnaMod);
    Console.WriteLine("Patched FNA: Game.BeginDraw (AndroidShouldSuppressDraw background hook)");

    // Rename assembly inside metadata? No, keep AssemblyName "FNA" so UnrailedGame references match!
    fnaMod.Write(Path.Combine(dstDir, "FNA.dll"));
    Console.WriteLine("Wrote patched FNA.dll");
}

// ---------------------------------------------------------------------------
// 2. Patch UnrailedGame.unpacked.dll -> UnrailedGame.android.dll
// ---------------------------------------------------------------------------
{
    var resolver = new DefaultAssemblyResolver();
    resolver.AddSearchDirectory(dstDir);
    resolver.AddSearchDirectory(srcRoot);
    using var mod = ModuleDefinition.ReadModule(
        srcUnrailed,
        new ReaderParameters { AssemblyResolver = resolver });

    var getEnv = mod.ImportReference(typeof(Environment).GetMethod("GetEnvironmentVariable", new[] { typeof(string) })!);
    var strConcat = mod.ImportReference(typeof(string).GetMethod("Concat", new[] { typeof(string), typeof(string) })!);

    // 2a. n.nU.A(D.DO) -> return "US";
    var tNu = mod.Types.First(t => t.FullName == "n.nU");
    var mCountry = tNu.Methods.First(m => m.Name == "A" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "D.DO");
    ReplaceWithReturnString(mCountry, "US");
    Console.WriteLine("Patched n.nU.A(DO) country check");

    // 2b. N.NQ.A() -> no-op (disable Win32/Mono.Runtime crash dumper)
    var tNq = mod.Types.First(t => t.FullName == "N.NQ");
    var mCrashInit = tNq.Methods.First(m => m.Name == "A" && m.Parameters.Count == 0);
    ReplaceWithVoidReturn(mCrashInit);
    Console.WriteLine("Patched N.NQ.A() crash handler");

    // 2c. x.xh..ctor() -> no-op (disable Discord SDK)
    var tDiscord = mod.Types.First(t => t.FullName == "x.xh");
    foreach (var ctor in tDiscord.Methods.Where(m => m.IsConstructor && !m.IsStatic))
    {
        ReplaceWithBaseObjectCtorAndReturn(mod, ctor);
    }
    Console.WriteLine("Patched x.xh..ctor() Discord bypass");

    // 2d. x.xH (Epic EOS replacement -> local Android identity)
    var tEos = mod.Types.First(t => t.FullName == "x.xH");
    tEos.IsPublic = true;
    var fldCvf = tEos.Fields.First(f => f.Name == "Cvf");
    var fldCvF = tEos.Fields.First(f => f.Name == "CvF");

    // Constructor xH(Nr): CvF = this; Cvf = P_0;
    var eosCtor = tEos.Methods.First(m => m.IsConstructor && !m.IsStatic && m.Parameters.Count == 1);
    {
        var il = eosCtor.Body.GetILProcessor();
        eosCtor.Body.Instructions.Clear();
        eosCtor.Body.ExceptionHandlers.Clear();
        eosCtor.Body.Variables.Clear();
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Call, mod.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes)!)));
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Stsfld, fldCvF));
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Ldarg_1));
        il.Append(il.Create(OpCodes.Stfld, fldCvf));
        il.Append(il.Create(OpCodes.Ret));
    }

    // Void no-ops on xH
    string[] voidMethods = { "j", "J", "h", "K", "b", "a", "C", "c", "B", "D", "E", "e", "F", "G", "H", "L" };
    foreach (var m in tEos.Methods)
    {
        if (m.IsConstructor) continue;
        string pSig = string.Join(",", m.Parameters.Select(p => p.ParameterType.Name));
        if (m.ReturnType.FullName == "System.Void")
        {
            if (m.Name == "A" && pSig == "Action") continue; // keep A(Action) -> runs callback immediately
            if (m.Name == "A" && pSig == "Dm") continue; // event setter
            if (m.Name == "A" && (pSig == "Int32,Action" || pSig == "Boolean,Action"))
            {
                ReplaceWithInvokeArg2Action(mod, m);
                continue;
            }
            if (voidMethods.Contains(m.Name) ||
                (m.Name == "A" && (pSig.StartsWith("Dn,") || pSig == "eq" || pSig.StartsWith("Boolean,Boolean") || pSig == "LeaderboardID,DR" || pSig.StartsWith("String,IntPtr") || pSig == "vf" || pSig == "SK" || pSig == "Gu" || pSig == "pE" || pSig == "pL" || pSig == "WN" || pSig == "Xz" || pSig == "vU" || pSig == "vL" || pSig == "va")) ||
                (m.Name == "a" && pSig == "String,Boolean"))
            {
                ReplaceWithVoidReturn(m);
            }
        }
        else if (m.ReturnType.FullName == "System.Boolean")
        {
            if (m.Name == "f") continue; // returns true
            if (m.Name == "A" && m.Parameters.Count == 5 &&
                m.Parameters[0].ParameterType.FullName == "System.String" &&
                m.Parameters[1].ParameterType.FullName == "System.String" &&
                m.Parameters[2].ParameterType.FullName == "System.Boolean" &&
                m.Parameters[3].ParameterType.FullName == "System.Int32")
            {
                continue; // hooked below for Android native soft keyboard dialog!
            }
            ReplaceWithReturnInt(m, 0); // false
        }
    }

    // xH.B(int) -> AndroidGetNick ?? UNRAILED_PLAYER_NAME
    var mNick = tEos.Methods.First(m => m.Name == "B" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Int32");
    var fldGetNick = AddStaticHookStringFunc(mod, tEos, "AndroidGetNick", mod.TypeSystem.Int32);
    ReplaceWithHookOrEnvString(mod, mNick, fldGetNick, true, getEnv, "UNRAILED_PLAYER_NAME", "AndroidPlayer");

    // xH.a(int) & xH.A(int) -> AndroidGetUserId ?? UNRAILED_USER_ID
    var fldGetUid = AddStaticHookStringFunc(mod, tEos, "AndroidGetUserId", mod.TypeSystem.Int32);
    var mUid = tEos.Methods.First(m => m.Name == "a" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Int32");
    ReplaceWithHookOrEnvString(mod, mUid, fldGetUid, true, getEnv, "UNRAILED_USER_ID", "ANDROID_0001");
    var mUid2 = tEos.Methods.First(m => m.Name == "A" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Int32");
    ReplaceWithHookOrEnvString(mod, mUid2, fldGetUid, true, getEnv, "UNRAILED_USER_ID", "ANDROID_0001");

    // xH.a(bool) -> id_token via AndroidGetIdToken ?? "android_local_token"
    var fldGetIdTok = AddStaticHookStringFunc(mod, tEos, "AndroidGetIdToken", mod.TypeSystem.Boolean);
    var mTok2 = tEos.Methods.First(m => m.Name == "a" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Boolean");
    ReplaceWithHookOrFallbackString(mod, mTok2, fldGetIdTok, true, "android_local_token");

    // xH.A(bool) -> ownershipToken via AndroidGetOwnershipToken ?? "android_local_token"
    var fldGetOwnTok = AddStaticHookStringFunc(mod, tEos, "AndroidGetOwnershipToken", mod.TypeSystem.Boolean);
    var mTok1 = tEos.Methods.First(m => m.Name == "A" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Boolean");
    ReplaceWithHookOrFallbackString(mod, mTok1, fldGetOwnTok, true, "android_local_token");

    // xH.i() -> ""
    var mI = tEos.Methods.First(m => m.Name == "i" && m.Parameters.Count == 0);
    ReplaceWithReturnString(mI, "");

    // xH.A(string, string, bool) -> return arg2 (fallback display name)
    var mDisp = tEos.Methods.First(m => m.Name == "A" && m.Parameters.Count == 3 && m.Parameters[0].ParameterType.FullName == "System.String");
    {
        var il = mDisp.Body.GetILProcessor();
        mDisp.Body.Instructions.Clear();
        mDisp.Body.ExceptionHandlers.Clear();
        mDisp.Body.Variables.Clear();
        il.Append(il.Create(OpCodes.Ldarg_2));
        il.Append(il.Create(OpCodes.Ret));
    }

    // xH.g() -> LanguageID (3 = Russian, 0 = English; use UNRAILED_LANG or English=0)
    var mLang = tEos.Methods.First(m => m.Name == "g" && m.Parameters.Count == 0);
    ReplaceWithReturnInt(mLang, 0);

    // xH.b(int) -> new xH.A(B(0), 0UL)
    var mUserObj = tEos.Methods.First(m => m.Name == "b" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.Int32");
    var tInnerA = tEos.NestedTypes.First(t => t.Name == "A");
    var innerACtor = tInnerA.Methods.First(m => m.IsConstructor);
    {
        var il = mUserObj.Body.GetILProcessor();
        mUserObj.Body.Instructions.Clear();
        mUserObj.Body.ExceptionHandlers.Clear();
        mUserObj.Body.Variables.Clear();
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Ldc_I4_0));
        il.Append(il.Create(OpCodes.Call, mNick));
        il.Append(il.Create(OpCodes.Ldc_I4_0));
        il.Append(il.Create(OpCodes.Conv_I8));
        il.Append(il.Create(OpCodes.Newobj, innerACtor));
        il.Append(il.Create(OpCodes.Ret));
    }
    Console.WriteLine("Patched x.xH (Epic EOS -> Android identity + Epic Online hooks)");

    // 2d2. a.aO (PhotonBridge router -> Official Cloud hooks OR libPhotonBridge.so LAN)
    PatchAoHooks(mod);
    Console.WriteLine("Patched a.aO (PhotonCloud / LAN dual-mode router hooks)");

    // 2e. x.xi..cctor() -> clean rewrite: set CYo = UNRAILED_SAVE_ROOT + "/", CYt, CYU, and StorageDevice.storageRoot = CYo
    var tXi = mod.Types.First(t => t.FullName == "x.xi");
    var fldCyo = tXi.Fields.First(f => f.Name == "CYo");
    var fldCyq = tXi.Fields.First(f => f.Name == "CYQ");
    var fldCyt = tXi.Fields.First(f => f.Name == "CYt");
    var fldCyu = tXi.Fields.First(f => f.Name == "CYU");
    var xiCctor = tXi.Methods.First(m => m.IsConstructor && m.IsStatic);
    var storageDevType = fnaModType(mod, "Microsoft.Xna.Framework.Storage.StorageDevice");
    {
        var typeGetTypeFromHandle = mod.ImportReference(typeof(Type).GetMethod("GetTypeFromHandle", new[] { typeof(RuntimeTypeHandle) })!);
        var getField = mod.ImportReference(typeof(Type).GetMethod("GetField", new[] { typeof(string), typeof(System.Reflection.BindingFlags) })!);
        var setValue = mod.ImportReference(typeof(System.Reflection.FieldInfo).GetMethod("SetValue", new[] { typeof(object), typeof(object) })!);

        xiCctor.Body.SimplifyMacros();
        var il = xiCctor.Body.GetILProcessor();
        var oldRet = xiCctor.Body.Instructions.Last();
        // Turn oldRet into Nop so branches targeting it fall through into our Android setup!
        oldRet.OpCode = OpCodes.Nop;
        oldRet.Operand = null;

        // Set CYo = (UNRAILED_SAVE_ROOT ?? ".") + "/"
        il.Append(il.Create(OpCodes.Ldstr, "UNRAILED_SAVE_ROOT"));
        il.Append(il.Create(OpCodes.Call, getEnv));
        var lblHaveRoot = il.Create(OpCodes.Ldstr, "/");
        il.Append(il.Create(OpCodes.Dup));
        il.Append(il.Create(OpCodes.Brtrue, lblHaveRoot));
        il.Append(il.Create(OpCodes.Pop));
        il.Append(il.Create(OpCodes.Ldstr, "."));
        il.Append(lblHaveRoot);
        il.Append(il.Create(OpCodes.Call, strConcat));
        il.Append(il.Create(OpCodes.Stsfld, fldCyo));

        // Set StorageDevice.storageRoot = CYo
        il.Append(il.Create(OpCodes.Ldtoken, storageDevType));
        il.Append(il.Create(OpCodes.Call, typeGetTypeFromHandle));
        il.Append(il.Create(OpCodes.Ldstr, "storageRoot"));
        il.Append(il.Create(OpCodes.Ldc_I4, (int)(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
        il.Append(il.Create(OpCodes.Callvirt, getField));
        il.Append(il.Create(OpCodes.Ldnull));
        il.Append(il.Create(OpCodes.Ldsfld, fldCyo));
        il.Append(il.Create(OpCodes.Callvirt, setValue));
        il.Append(il.Create(OpCodes.Ret));

        xiCctor.Body.OptimizeMacros();
        Console.WriteLine("Patched x.xi..cctor cleanly with SimplifyMacros/OptimizeMacros");
    }

    // 2f. E.ER..ctor() -> avoid Process.MainModule.FileName check on osx (always "Content")
    var tEr = mod.Types.First(t => t.FullName == "E.ER");
    var erCtor = tEr.Methods.First(m => m.IsConstructor && !m.IsStatic);
    int osxPatched = 0;
    foreach (var ins in erCtor.Body.Instructions)
    {
        if (ins.OpCode == OpCodes.Ldstr && (string)ins.Operand == "../Resources/Content")
        {
            ins.Operand = "Content";
            osxPatched++;
        }
    }
    Console.WriteLine($"Patched E.ER..ctor Content path ({osxPatched})");

    // 2g. E.ER.A(object, EventArgs) -> PreferMultiSampling = false for Mali-G68/G720
    int msaaPatched = 0;
    foreach (var m in tEr.Methods)
    {
        if (!m.HasBody) continue;
        var insns = m.Body.Instructions;
        for (int i = 1; i < insns.Count; i++)
        {
            if (insns[i].OpCode == OpCodes.Callvirt &&
                insns[i].Operand is MethodReference mr &&
                mr.Name == "set_PreferMultiSampling" &&
                insns[i - 1].OpCode == OpCodes.Ldc_I4_1)
            {
                insns[i - 1].OpCode = OpCodes.Ldc_I4_0;
                msaaPatched++;
            }
        }
    }
    Console.WriteLine($"Patched PreferMultiSampling=false ({msaaPatched})");

    // 2g2. E.ER.A(int, int) & E.ER.a(EQ) -> allow Resolution changes in ALL window modes (Fullscreen, Borderless, Windowed)
    // On PC, Borderless/Fullscreen forces PreferredBackBufferWidth/Height = ZH (monitor native), ignoring ResolutionSelector!
    PatchErResolutionAndWindowMode(tEr);
    Console.WriteLine("Patched E.ER resolution scaling for all window modes");

    // 2h. Replace all "Content\\..." strings with "Content/..." across entire assembly
    int backslashFixed = 0;
    foreach (var t in mod.Types)
    {
        foreach (var m in t.Methods)
        {
            if (!m.HasBody) continue;
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && s.Contains("Content\\"))
                {
                    ins.Operand = s.Replace('\\', '/');
                    backslashFixed++;
                }
            }
        }
    }
    Console.WriteLine($"Normalized Content\\\\ -> Content/ strings: {backslashFixed}");

    // 2i. Patch FreeType glyph offset in n.nW if != 152
    if (ftGlyphOffset != 152)
    {
        var tNw = mod.Types.First(t => t.FullName == "n.nW");
        int ftPatched = 0;
        foreach (var m in tNw.Methods)
        {
            if (!m.HasBody) continue;
            foreach (var ins in m.Body.Instructions)
            {
                if ((ins.OpCode == OpCodes.Ldc_I4 && (int)ins.Operand == 152) ||
                    (ins.OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(ins.Operand) == 152))
                {
                    ins.OpCode = OpCodes.Ldc_I4;
                    ins.Operand = ftGlyphOffset;
                    ftPatched++;
                }
            }
        }
        Console.WriteLine($"Patched n.nW FreeType glyph offset 152 -> {ftGlyphOffset} ({ftPatched})");
    }

    // 2j. Guard Z.ZW.aV() against Task<bool>.Result == true race condition causing false "NotConnected"
    PatchZwAvRace(mod);
    Console.WriteLine("Patched Z.ZW.aV() Task<bool> Result==true race guard");

    // 2k. Make x.xi.a() a no-op (avoids synchronous main-thread ownership HTTP on train crash & route completion)
    {
        var mXiA = tXi.Methods.First(m => m.Name == "a" && m.Parameters.Count == 0 && m.ReturnType.FullName == "System.Void");
        ReplaceWithVoidReturn(mXiA);
        Console.WriteLine("Patched x.xi.a() -> no-op (no blocking HTTP on train destroy / route end)");
    }

    // 2l. Guard o.oG.A(GameTime) against null ER.C().c() when hosting
    PatchOgNullRoomGuard(mod);
    Console.WriteLine("Patched o.oG.A(GameTime) ER.C().c() null guard");

    // 2m. Clamp negative ContentLength in G.GJ.a() before new MemoryStream(int)
    PatchGjContentLengthClamp(mod);
    Console.WriteLine("Patched G.GJ.a() ContentLength >= 0 clamp");

    // 2n. Universal graphics optimizations: MSAA 0/2/4x + Shadow resolution hooks, native Graphics menu hooks, DiscardContents
    PatchAndroidGraphicsSettings(mod);
    Console.WriteLine("Patched c.cV, d.ds, z.zB (Android MSAA/Shadow hooks, native Graphics menu, DiscardContents)");

    // 2o. Android UX: Native soft keyboard for Session ID / Seed (aAT + xH), Clear Pings hook (aAy.S), and auto-skip spotlight hints (Y.Yh)
    PatchAndroidTextInput(mod, tEos);
    Console.WriteLine("Patched a.a.aAT & x.xH (Android native soft keyboard for Session ID / Map Seed)");

    PatchAndroidClearPingsHook(mod);
    Console.WriteLine("Patched a.a.aAy.S(ES) (Android clear active + placed pings hook)");

    PatchSkipSpotlightHints(mod);
    Console.WriteLine("Patched Y.Yh.C(ES) (auto-skip dimmed spotlight tutorial hints)");

    PatchAndroidDynamicInput(mod);
    Console.WriteLine("Patched F.FB.A(GameTime) & input wrappers (dynamic Touch <-> Gamepad switching)");

    mod.Write(Path.Combine(dstDir, "UnrailedPCEpic.dll"));
    Console.WriteLine("Wrote patched UnrailedPCEpic.dll");
}

// 3. Copy companion managed DLLs
string[] copyDlls = {
    "Newtonsoft.Json.dll",
    "K4os.Compression.LZ4.dll",
    "K4os.Compression.LZ4.Streams.dll",
    "K4os.Hash.xxHash.dll",
    "System.Buffers.dll",
    "System.Memory.dll",
    "System.Runtime.CompilerServices.Unsafe.dll"
};
foreach (var d in copyDlls)
{
    File.Copy(Path.Combine(srcRoot, d), Path.Combine(dstDir, d), overwrite: true);
}
// UnrailedCrashDumper.exe -> UnrailedCrashDumper.dll
File.Copy(Path.Combine(srcRoot, "UnrailedCrashDumper.exe"), Path.Combine(dstDir, "UnrailedCrashDumper.dll"), overwrite: true);
Console.WriteLine("Copied companion managed DLLs to " + dstDir);

static TypeReference fnaModType(ModuleDefinition mod, string fullName)
{
    return mod.TypeSystem.Object.Scope is AssemblyNameReference
        ? new TypeReference("Microsoft.Xna.Framework.Storage", "StorageDevice", mod,
            mod.AssemblyReferences.First(a => a.Name == "FNA"))
        : throw new Exception("Cannot resolve FNA scope");
}

static void ReplaceWithVoidReturn(MethodDefinition m)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ret));
}

static void ReplaceWithInvokeArg2Action(ModuleDefinition mod, MethodDefinition m)
{
    var actionRef = MakeCoreDelegateType(mod, isFunc: false);
    var invokeRef = new MethodReference("Invoke", mod.TypeSystem.Void, actionRef) { HasThis = true };
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    var lblRet = il.Create(OpCodes.Ret);
    il.Append(il.Create(OpCodes.Ldarg_2));
    il.Append(il.Create(OpCodes.Brfalse, lblRet));
    il.Append(il.Create(OpCodes.Ldarg_2));
    il.Append(il.Create(OpCodes.Callvirt, invokeRef));
    il.Append(lblRet);
}

static void ReplaceWithBaseObjectCtorAndReturn(ModuleDefinition mod, MethodDefinition m)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Call, mod.ImportReference(typeof(object).GetConstructor(Type.EmptyTypes)!)));
    il.Append(il.Create(OpCodes.Ret));
}

static void ReplaceWithReturnInt(MethodDefinition m, int val)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ldc_I4, val));
    il.Append(il.Create(OpCodes.Ret));
}

static void ReplaceWithReturnNull(MethodDefinition m)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ldnull));
    il.Append(il.Create(OpCodes.Ret));
}

static void ReplaceWithReturnString(MethodDefinition m, string val)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ldstr, val));
    il.Append(il.Create(OpCodes.Ret));
}

static void ReplaceWithEnvString(ModuleDefinition mod, MethodDefinition m, MethodReference getEnv, string varName, string fallback)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ldstr, varName));
    il.Append(il.Create(OpCodes.Call, getEnv));
    il.Append(il.Create(OpCodes.Dup));
    var lblDone = il.Create(OpCodes.Ret);
    il.Append(il.Create(OpCodes.Brtrue_S, lblDone));
    il.Append(il.Create(OpCodes.Pop));
    il.Append(il.Create(OpCodes.Ldstr, fallback));
    il.Append(lblDone);
}

static void InjectAndroidScaledDisplayModes(ModuleDefinition fnaMod, TypeDefinition fnaPlat)
{
    var tDisplayMode = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Graphics.DisplayMode");
    var tSurfaceFormat = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Graphics.SurfaceFormat");
    var dmCtor = tDisplayMode.Methods.First(m =>
        m.IsConstructor && m.Parameters.Count == 3 &&
        m.Parameters[0].ParameterType.FullName == "System.Int32" &&
        m.Parameters[1].ParameterType.FullName == "System.Int32" &&
        m.Parameters[2].ParameterType.FullName == tSurfaceFormat.FullName);
    var dmGetWidth = tDisplayMode.Methods.First(m => m.Name == "get_Width");
    var dmGetHeight = tDisplayMode.Methods.First(m => m.Name == "get_Height");

    var tListOpen = fnaMod.ImportReference(typeof(System.Collections.Generic.List<>));
    var listRef = new GenericInstanceType(tListOpen);
    listRef.GenericArguments.Add(tDisplayMode);

    var mGetCount = new MethodReference("get_Count", fnaMod.TypeSystem.Int32, listRef) { HasThis = true };
    var tVar0 = tListOpen.GenericParameters[0];
    var mGetItem = new MethodReference("get_Item", tVar0, listRef) { HasThis = true };
    mGetItem.Parameters.Add(new ParameterDefinition(fnaMod.TypeSystem.Int32));
    var mAdd = new MethodReference("Add", fnaMod.TypeSystem.Void, listRef) { HasThis = true };
    mAdd.Parameters.Add(new ParameterDefinition(tVar0));
    var mClear = new MethodReference("Clear", fnaMod.TypeSystem.Void, listRef) { HasThis = true };

    // Create private static void INTERNAL_AddScaledDisplayModes(List<DisplayMode> list)
    var helper = new MethodDefinition(
        "INTERNAL_AddScaledDisplayModes",
        MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig,
        fnaMod.TypeSystem.Void);
    helper.Parameters.Add(new ParameterDefinition("list", ParameterAttributes.None, listRef));
    helper.Body.InitLocals = true;

    var vNat = new VariableDefinition(tDisplayMode); // 0
    var vNw = new VariableDefinition(fnaMod.TypeSystem.Int32); // 1
    var vNh = new VariableDefinition(fnaMod.TypeSystem.Int32); // 2
    var vPcts = new VariableDefinition(new ArrayType(fnaMod.TypeSystem.Int32)); // 3
    var vIdx = new VariableDefinition(fnaMod.TypeSystem.Int32); // 4
    var vW = new VariableDefinition(fnaMod.TypeSystem.Int32); // 5
    var vH = new VariableDefinition(fnaMod.TypeSystem.Int32); // 6
    var vPrevW = new VariableDefinition(fnaMod.TypeSystem.Int32); // 7
    helper.Body.Variables.Add(vNat);
    helper.Body.Variables.Add(vNw);
    helper.Body.Variables.Add(vNh);
    helper.Body.Variables.Add(vPcts);
    helper.Body.Variables.Add(vIdx);
    helper.Body.Variables.Add(vW);
    helper.Body.Variables.Add(vH);
    helper.Body.Variables.Add(vPrevW);

    var il = helper.Body.GetILProcessor();
    var lblRet = il.Create(OpCodes.Ret);

    // if (list == null || list.Count != 1) return;
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Brfalse, lblRet));
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Callvirt, mGetCount));
    il.Append(il.Create(OpCodes.Ldc_I4_1));
    il.Append(il.Create(OpCodes.Bne_Un, lblRet));

    // nat = list[0]; nw = nat.Width; nh = nat.Height;
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Ldc_I4_0));
    il.Append(il.Create(OpCodes.Callvirt, mGetItem));
    il.Append(il.Create(OpCodes.Stloc, vNat));
    il.Append(il.Create(OpCodes.Ldloc, vNat));
    il.Append(il.Create(OpCodes.Callvirt, dmGetWidth));
    il.Append(il.Create(OpCodes.Stloc, vNw));
    il.Append(il.Create(OpCodes.Ldloc, vNat));
    il.Append(il.Create(OpCodes.Callvirt, dmGetHeight));
    il.Append(il.Create(OpCodes.Stloc, vNh));

    // if (nw < 640 || nh < 360) return;
    il.Append(il.Create(OpCodes.Ldloc, vNw));
    il.Append(il.Create(OpCodes.Ldc_I4, 640));
    il.Append(il.Create(OpCodes.Blt, lblRet));
    il.Append(il.Create(OpCodes.Ldloc, vNh));
    il.Append(il.Create(OpCodes.Ldc_I4, 360));
    il.Append(il.Create(OpCodes.Blt, lblRet));

    // list.Clear(); prevW = 0;
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Callvirt, mClear));
    il.Append(il.Create(OpCodes.Ldc_I4_0));
    il.Append(il.Create(OpCodes.Stloc, vPrevW));

    // pcts = new int[] { 40, 50, 60, 70, 80, 90 };
    int[] pctValues = { 40, 50, 60, 70, 80, 90 };
    il.Append(il.Create(OpCodes.Ldc_I4, pctValues.Length));
    il.Append(il.Create(OpCodes.Newarr, fnaMod.TypeSystem.Int32));
    for (int k = 0; k < pctValues.Length; k++)
    {
        il.Append(il.Create(OpCodes.Dup));
        il.Append(il.Create(OpCodes.Ldc_I4, k));
        il.Append(il.Create(OpCodes.Ldc_I4, pctValues[k]));
        il.Append(il.Create(OpCodes.Stelem_I4));
    }
    il.Append(il.Create(OpCodes.Stloc, vPcts));

    // for (idx = 0; idx < pcts.Length; idx++)
    il.Append(il.Create(OpCodes.Ldc_I4_0));
    il.Append(il.Create(OpCodes.Stloc, vIdx));
    var lblLoopCheck = il.Create(OpCodes.Ldloc, vIdx);
    var lblLoopBody = il.Create(OpCodes.Ldloc, vNw);
    il.Append(il.Create(OpCodes.Br, lblLoopCheck));

    // w = ((nw * pcts[idx]) / 100) & ~1; h = ((nh * pcts[idx]) / 100) & ~1;
    il.Append(lblLoopBody);
    il.Append(il.Create(OpCodes.Ldloc, vPcts));
    il.Append(il.Create(OpCodes.Ldloc, vIdx));
    il.Append(il.Create(OpCodes.Ldelem_I4));
    il.Append(il.Create(OpCodes.Mul));
    il.Append(il.Create(OpCodes.Ldc_I4, 100));
    il.Append(il.Create(OpCodes.Div));
    il.Append(il.Create(OpCodes.Ldc_I4, -2));
    il.Append(il.Create(OpCodes.And));
    il.Append(il.Create(OpCodes.Stloc, vW));

    il.Append(il.Create(OpCodes.Ldloc, vNh));
    il.Append(il.Create(OpCodes.Ldloc, vPcts));
    il.Append(il.Create(OpCodes.Ldloc, vIdx));
    il.Append(il.Create(OpCodes.Ldelem_I4));
    il.Append(il.Create(OpCodes.Mul));
    il.Append(il.Create(OpCodes.Ldc_I4, 100));
    il.Append(il.Create(OpCodes.Div));
    il.Append(il.Create(OpCodes.Ldc_I4, -2));
    il.Append(il.Create(OpCodes.And));
    il.Append(il.Create(OpCodes.Stloc, vH));

    // if (w >= 640 && h >= 360 && w < nw && h < nh && w != prevW) { list.Add(new DisplayMode(w, h, 0)); prevW = w; }
    var lblNextIter = il.Create(OpCodes.Ldloc, vIdx);
    il.Append(il.Create(OpCodes.Ldloc, vW));
    il.Append(il.Create(OpCodes.Ldc_I4, 640));
    il.Append(il.Create(OpCodes.Blt, lblNextIter));
    il.Append(il.Create(OpCodes.Ldloc, vH));
    il.Append(il.Create(OpCodes.Ldc_I4, 360));
    il.Append(il.Create(OpCodes.Blt, lblNextIter));
    il.Append(il.Create(OpCodes.Ldloc, vW));
    il.Append(il.Create(OpCodes.Ldloc, vNw));
    il.Append(il.Create(OpCodes.Bge, lblNextIter));
    il.Append(il.Create(OpCodes.Ldloc, vH));
    il.Append(il.Create(OpCodes.Ldloc, vNh));
    il.Append(il.Create(OpCodes.Bge, lblNextIter));
    il.Append(il.Create(OpCodes.Ldloc, vW));
    il.Append(il.Create(OpCodes.Ldloc, vPrevW));
    il.Append(il.Create(OpCodes.Beq, lblNextIter));

    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Ldloc, vW));
    il.Append(il.Create(OpCodes.Ldloc, vH));
    il.Append(il.Create(OpCodes.Ldc_I4_0)); // SurfaceFormat.Color
    il.Append(il.Create(OpCodes.Newobj, dmCtor));
    il.Append(il.Create(OpCodes.Callvirt, mAdd));
    il.Append(il.Create(OpCodes.Ldloc, vW));
    il.Append(il.Create(OpCodes.Stloc, vPrevW));

    // idx++
    il.Append(lblNextIter);
    il.Append(il.Create(OpCodes.Ldc_I4_1));
    il.Append(il.Create(OpCodes.Add));
    il.Append(il.Create(OpCodes.Stloc, vIdx));

    // condition: idx < pcts.Length
    il.Append(lblLoopCheck);
    il.Append(il.Create(OpCodes.Ldloc, vPcts));
    il.Append(il.Create(OpCodes.Ldlen));
    il.Append(il.Create(OpCodes.Conv_I4));
    il.Append(il.Create(OpCodes.Blt, lblLoopBody));

    // Finally append original native mode at the end: list.Add(nat);
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Ldloc, vNat));
    il.Append(il.Create(OpCodes.Callvirt, mAdd));
    il.Append(lblRet);

    fnaPlat.Methods.Add(helper);

    // Inject call INTERNAL_AddScaledDisplayModes(list) right before `newobj DisplayModeCollection` in GetGraphicsAdapters()
    var getAdapters = fnaPlat.Methods.First(m => m.Name == "GetGraphicsAdapters");
    var gIl = getAdapters.Body.GetILProcessor();
    var targetNewObj = getAdapters.Body.Instructions.First(ins =>
        ins.OpCode == OpCodes.Newobj &&
        ins.Operand is MethodReference mr &&
        mr.DeclaringType.Name == "DisplayModeCollection");
    // Top of stack right before `newobj DisplayModeCollection` is `list`! Dup it, call helper, then DisplayModeCollection ctor consumes `list`.
    gIl.InsertBefore(targetNewObj, gIl.Create(OpCodes.Dup));
    gIl.InsertBefore(targetNewObj, gIl.Create(OpCodes.Call, helper));
}

static void PatchFnaDrawIndexedPrimitivesRange(ModuleDefinition fnaMod)
{
    var tGd = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Graphics.GraphicsDevice");
    var mDraw = tGd.Methods.First(m => m.Name == "DrawIndexedPrimitives" && m.Parameters.Count == 6);
    var fldBindings = tGd.Fields.First(f => f.Name == "vertexBufferBindings");
    var fldCount = tGd.Fields.First(f => f.Name == "vertexBufferCount");
    var tBinding = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Graphics.VertexBufferBinding");
    var mGetVb = tBinding.Methods.First(m => m.Name == "get_VertexBuffer");
    var tVb = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Graphics.VertexBuffer");
    var mGetVertexCount = tVb.Methods.First(m => m.Name == "get_VertexCount");

    mDraw.Body.SimplifyMacros();
    mDraw.Body.InitLocals = true;
    var vVb = new VariableDefinition(tVb);
    var vN = new VariableDefinition(fnaMod.TypeSystem.Int32);
    mDraw.Body.Variables.Add(vVb);
    mDraw.Body.Variables.Add(vN);

    var il = mDraw.Body.GetILProcessor();
    var first = mDraw.Body.Instructions[0];

    // if (numVertices <= 0 && vertexBufferCount > 0) {
    //     vb = vertexBufferBindings[0].vertexBuffer;
    //     if (vb != null) {
    //         n = vb.VertexCount - minVertexIndex - (baseVertex > 0 ? baseVertex : 0);
    //         numVertices = (n > 0) ? n : 1;
    //     }
    // }
    il.InsertBefore(first, il.Create(OpCodes.Ldarg, mDraw.Parameters[3])); // numVertices
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Bgt, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldCount));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Ble, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldBindings));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldelema, tBinding));
    il.InsertBefore(first, il.Create(OpCodes.Call, mGetVb));
    il.InsertBefore(first, il.Create(OpCodes.Stloc, vVb));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vVb));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vVb));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, mGetVertexCount));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg, mDraw.Parameters[2])); // minVertexIndex
    il.InsertBefore(first, il.Create(OpCodes.Sub));
    il.InsertBefore(first, il.Create(OpCodes.Stloc, vN));

    var lblSkipBase = il.Create(OpCodes.Ldloc, vN);
    il.InsertBefore(first, il.Create(OpCodes.Ldarg, mDraw.Parameters[1])); // baseVertex
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Ble, lblSkipBase));
    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vN));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg, mDraw.Parameters[1]));
    il.InsertBefore(first, il.Create(OpCodes.Sub));
    il.InsertBefore(first, il.Create(OpCodes.Stloc, vN));

    il.InsertBefore(first, lblSkipBase);
    var lblSetOne = il.Create(OpCodes.Ldc_I4_1);
    var insStore = il.Create(OpCodes.Starg, mDraw.Parameters[3]);
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Ble, lblSetOne));
    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vN));
    il.InsertBefore(first, il.Create(OpCodes.Br, insStore));
    il.InsertBefore(first, lblSetOne);
    il.InsertBefore(first, insStore);

    mDraw.Body.OptimizeMacros();
}

static void PatchErResolutionAndWindowMode(TypeDefinition tEr)
{
    var fldZj = tEr.Fields.First(f => f.Name == "ZJ");
    var tGi = fldZj.FieldType.Resolve();
    var fldAhD = tGi.Fields.First(f => f.Name == "ahD");
    var fldAhd = tGi.Fields.First(f => f.Name == "ahd");

    // 1. E.ER.A(int P_0, int P_1): always set PreferredBackBufferWidth/Height regardless of windowmode!
    // Identify `if (D() == EQ.yn)` in E.ER.A(int, int):
    // IL calls `E.ER::D()`, pushes `1` (`EQ.yn`), then `bne.un.s` skipping PreferredBackBuffer setters.
    var mSetRes = tEr.Methods.First(m =>
        m.IsStatic && m.Name == "A" && m.Parameters.Count == 2 &&
        m.Parameters[0].ParameterType.FullName == "System.Int32" &&
        m.Parameters[1].ParameterType.FullName == "System.Int32");
    mSetRes.Body.SimplifyMacros();
    bool removedWindowModeGuard = false;
    var insns = mSetRes.Body.Instructions;
    for (int i = 0; i + 2 < insns.Count; i++)
    {
        if (insns[i].OpCode == OpCodes.Call &&
            insns[i].Operand is MethodReference mr &&
            mr.Name == "D" &&
            (insns[i + 1].OpCode == OpCodes.Ldc_I4_1 || (insns[i + 1].OpCode == OpCodes.Ldc_I4 && (int)insns[i + 1].Operand == 1)) &&
            (insns[i + 2].OpCode == OpCodes.Bne_Un || insns[i + 2].OpCode == OpCodes.Bne_Un_S))
        {
            insns[i].OpCode = OpCodes.Nop;
            insns[i].Operand = null;
            insns[i + 1].OpCode = OpCodes.Nop;
            insns[i + 1].Operand = null;
            insns[i + 2].OpCode = OpCodes.Nop;
            insns[i + 2].Operand = null;
            removedWindowModeGuard = true;
            break;
        }
    }
    if (!removedWindowModeGuard)
    {
        throw new Exception("Failed to find D() == EQ.yn guard in E.ER.A(int, int)");
    }
    mSetRes.Body.OptimizeMacros();

    // 2. E.ER.a(EQ P_0): whenever setting BackBuffer from ZH, read ZJ instead if ZJ.ahD > 0 (preserve chosen resolution across window mode toggles!)
    var mSetWinMode = tEr.Methods.First(m =>
        m.IsStatic && m.Name == "a" && m.Parameters.Count == 1 &&
        m.Parameters[0].ParameterType.Name == "EQ");
    mSetWinMode.Body.SimplifyMacros();
    var wIl = mSetWinMode.Body.GetILProcessor();
    var wInsns = mSetWinMode.Body.Instructions.ToList();
    int zhReplaced = 0;
    for (int i = 0; i < wInsns.Count; i++)
    {
        if (wInsns[i].OpCode == OpCodes.Ldsflda &&
            wInsns[i].Operand is FieldReference fr &&
            fr.Name == "ZH" &&
            i + 1 < wInsns.Count &&
            wInsns[i + 1].OpCode == OpCodes.Ldfld &&
            wInsns[i + 1].Operand is FieldReference dimFld &&
            (dimFld.Name == "ahD" || dimFld.Name == "ahd"))
        {
            // Replace: `ldsflda ZH; ldfld dim`
            // With:    `(ZJ.ahD > 0 ? ldsflda ZJ : ldsflda ZH); ldfld dim`
            var ldDim = wInsns[i + 1];
            var lblLoadZh = wInsns[i];
            var lblHaveAddr = ldDim;

            wIl.InsertBefore(lblLoadZh, wIl.Create(OpCodes.Ldsflda, fldZj));
            wIl.InsertBefore(lblLoadZh, wIl.Create(OpCodes.Ldfld, fldAhD));
            wIl.InsertBefore(lblLoadZh, wIl.Create(OpCodes.Ldc_I4_0));
            wIl.InsertBefore(lblLoadZh, wIl.Create(OpCodes.Ble, lblLoadZh));
            wIl.InsertBefore(lblLoadZh, wIl.Create(OpCodes.Ldsflda, fldZj));
            wIl.InsertBefore(lblLoadZh, wIl.Create(OpCodes.Br, lblHaveAddr));
            zhReplaced++;
        }
    }
    if (zhReplaced == 0)
    {
        throw new Exception("Failed to find ZH field loads in E.ER.a(EQ)");
    }
    mSetWinMode.Body.OptimizeMacros();
    Console.WriteLine($"  ER.a(EQ) preserved ZJ across {zhReplaced} ZH loads");
}

static TypeReference MakeCoreDelegateType(ModuleDefinition mod, bool isFunc, params TypeReference[] genericArgs)
{
    if (!isFunc && genericArgs.Length == 0)
    {
        return new TypeReference("System", "Action", mod, mod.TypeSystem.CoreLibrary);
    }
    string openName = (isFunc ? "Func`" : "Action`") + genericArgs.Length;
    var openRef = new TypeReference("System", openName, mod, mod.TypeSystem.CoreLibrary);
    for (int i = 0; i < genericArgs.Length; i++)
    {
        openRef.GenericParameters.Add(new GenericParameter(openRef));
    }
    var git = new GenericInstanceType(openRef);
    foreach (var a in genericArgs) git.GenericArguments.Add(a);
    return git;
}

static FieldDefinition AddStaticHookStringFunc(ModuleDefinition mod, TypeDefinition owner, string fieldName, TypeReference argType)
{
    var delType = MakeCoreDelegateType(mod, isFunc: true, argType, mod.TypeSystem.String);
    var fld = new FieldDefinition(fieldName, FieldAttributes.Public | FieldAttributes.Static, delType);
    owner.Fields.Add(fld);
    return fld;
}

static MethodReference ImportGenericInvoke(ModuleDefinition mod, TypeReference delType)
{
    if (delType is GenericInstanceType git)
    {
        var openRef = git.ElementType;
        int n = openRef.GenericParameters.Count;
        bool isFunc = openRef.Name.StartsWith("Func`", StringComparison.Ordinal);
        TypeReference retType = isFunc ? openRef.GenericParameters[n - 1] : mod.TypeSystem.Void;
        int paramCount = isFunc ? n - 1 : n;
        var mr = new MethodReference("Invoke", retType, git) { HasThis = true };
        for (int i = 0; i < paramCount; i++)
        {
            mr.Parameters.Add(new ParameterDefinition(openRef.GenericParameters[i]));
        }
        return mr;
    }
    return new MethodReference("Invoke", mod.TypeSystem.Void, delType) { HasThis = true };
}

static void ReplaceWithHookOrEnvString(ModuleDefinition mod, MethodDefinition m, FieldDefinition hookFld, bool hasArg1, MethodReference getEnv, string varName, string fallback)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();

    var invokeRef = ImportGenericInvoke(mod, hookFld.FieldType);

    var lblEnv = il.Create(OpCodes.Ldstr, varName);
    var lblHookDone = il.Create(OpCodes.Ret);

    il.Append(il.Create(OpCodes.Ldsfld, hookFld));
    il.Append(il.Create(OpCodes.Brfalse, lblEnv));
    il.Append(il.Create(OpCodes.Ldsfld, hookFld));
    if (hasArg1) il.Append(il.Create(OpCodes.Ldarg_1));
    il.Append(il.Create(OpCodes.Callvirt, invokeRef));
    il.Append(il.Create(OpCodes.Dup));
    il.Append(il.Create(OpCodes.Brtrue, lblHookDone));
    il.Append(il.Create(OpCodes.Pop));

    il.Append(lblEnv);
    il.Append(il.Create(OpCodes.Call, getEnv));
    il.Append(il.Create(OpCodes.Dup));
    il.Append(il.Create(OpCodes.Brtrue, lblHookDone));
    il.Append(il.Create(OpCodes.Pop));
    il.Append(il.Create(OpCodes.Ldstr, fallback));
    il.Append(lblHookDone);
}

static void ReplaceWithHookOrFallbackString(ModuleDefinition mod, MethodDefinition m, FieldDefinition hookFld, bool hasArg1, string fallback)
{
    var il = m.Body.GetILProcessor();
    m.Body.Instructions.Clear();
    m.Body.ExceptionHandlers.Clear();
    m.Body.Variables.Clear();

    var invokeRef = ImportGenericInvoke(mod, hookFld.FieldType);

    var lblFallback = il.Create(OpCodes.Ldstr, fallback);
    var lblDone = il.Create(OpCodes.Ret);

    il.Append(il.Create(OpCodes.Ldsfld, hookFld));
    il.Append(il.Create(OpCodes.Brfalse, lblFallback));
    il.Append(il.Create(OpCodes.Ldsfld, hookFld));
    if (hasArg1) il.Append(il.Create(OpCodes.Ldarg_1));
    il.Append(il.Create(OpCodes.Callvirt, invokeRef));
    il.Append(il.Create(OpCodes.Dup));
    il.Append(il.Create(OpCodes.Brtrue, lblDone));
    il.Append(il.Create(OpCodes.Pop));

    il.Append(lblFallback);
    il.Append(lblDone);
}

static void PatchAoHooks(ModuleDefinition mod)
{
    var tAo = mod.Types.First(t => t.FullName == "a.aO");
    var tAm = mod.Types.First(t => t.FullName == "a.am");
    var tAn = mod.Types.First(t => t.FullName == "a.aN");

    var fldUseOfficial = new FieldDefinition("AndroidUseOfficialCloud", FieldAttributes.Public | FieldAttributes.Static, mod.TypeSystem.Boolean);
    tAo.Fields.Add(fldUseOfficial);

    TypeReference Action0() => MakeCoreDelegateType(mod, isFunc: false);
    TypeReference ActionN(params TypeReference[] args) => MakeCoreDelegateType(mod, isFunc: false, args);
    TypeReference FuncN(params TypeReference[] args) => MakeCoreDelegateType(mod, isFunc: true, args);

    FieldDefinition AddHook(string name, TypeReference delType)
    {
        var fd = new FieldDefinition(name, FieldAttributes.Public | FieldAttributes.Static, delType);
        tAo.Fields.Add(fd);
        return fd;
    }

    MethodDefinition FindAo(string name, params string[] paramTypeNames)
    {
        return tAo.Methods.First(m =>
            m.Name == name &&
            m.Parameters.Count == paramTypeNames.Length &&
            m.Parameters.Select((p, idx) => p.ParameterType.Name == paramTypeNames[idx]).All(x => x));
    }

    void PrependHook(MethodDefinition m, FieldDefinition hookFld)
    {
        m.Body.SimplifyMacros();
        var il = m.Body.GetILProcessor();
        var first = m.Body.Instructions[0];
        var invokeRef = ImportGenericInvoke(mod, hookFld.FieldType);

        // if (AndroidUseOfficialCloud && hookFld != null) { return hookFld(args...); }
        il.InsertBefore(first, il.Create(OpCodes.Ldsfld, fldUseOfficial));
        il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
        il.InsertBefore(first, il.Create(OpCodes.Ldsfld, hookFld));
        il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
        il.InsertBefore(first, il.Create(OpCodes.Ldsfld, hookFld));
        for (int i = 0; i < m.Parameters.Count; i++)
        {
            il.InsertBefore(first, il.Create(OpCodes.Ldarg, m.Parameters[i]));
        }
        il.InsertBefore(first, il.Create(OpCodes.Callvirt, invokeRef));
        il.InsertBefore(first, il.Create(OpCodes.Ret));
        m.Body.OptimizeMacros();
    }

    var tsStr = mod.TypeSystem.String;
    var tsBool = mod.TypeSystem.Boolean;
    var tsInt = mod.TypeSystem.Int32;
    var tsByte = mod.TypeSystem.Byte;
    var tsBytes = new ArrayType(tsByte);

    PrependHook(FindAo("B"), AddHook("HookIsInitialized", FuncN(tsBool)));
    PrependHook(FindAo("A", "String", "String"), AddHook("HookInit", FuncN(tsStr, tsStr, tsBool)));
    PrependHook(FindAo("A", "String"), AddHook("HookPingRegion", ActionN(tsStr)));
    PrependHook(FindAo("b"), AddHook("HookDispose", Action0()));
    PrependHook(FindAo("C"), AddHook("HookDisconnect", Action0()));
    PrependHook(FindAo("A", "String", "String", "String", "String", "aM", "String", "String"),
        AddHook("HookConnectToRegionMaster", FuncN(tsStr, tsStr, tsStr, tsStr, tsInt, tsStr, tsStr, tsBool)));
    PrependHook(FindAo("A", "String", "String", "String", "aM", "String", "String"),
        AddHook("HookConnectToNameServer", FuncN(tsStr, tsStr, tsStr, tsInt, tsStr, tsStr, tsBool)));
    PrependHook(FindAo("c"), AddHook("HookGetState", FuncN(tsInt)));
    PrependHook(FindAo("D"), AddHook("HookGetLastJoinError", FuncN(tsInt)));
    PrependHook(FindAo("d"), AddHook("HookService", Action0()));
    PrependHook(FindAo("A", "String", "Boolean", "Int32", "Int32", "Int32", "Int32"),
        AddHook("HookOpJoinOrCreateRoom", FuncN(tsStr, tsBool, tsInt, tsInt, tsInt, tsInt, tsBool)));
    PrependHook(FindAo("a", "String"), AddHook("HookOpJoinRoom", FuncN(tsStr, tsBool)));
    PrependHook(FindAo("B", "String"), AddHook("HookOpJoinRandomRoom", FuncN(tsStr, tsBool)));
    PrependHook(FindAo("e"), AddHook("HookOpLeaveRoom", FuncN(tsBool)));
    PrependHook(FindAo("A", "String", "Boolean", "Boolean", "Int32", "Int32", "Int32", "Int32", "Int32"),
        AddHook("HookSetRoomSettings", FuncN(tsStr, tsBool, tsBool, tsInt, tsInt, tsInt, tsInt, tsInt, tsBool)));
    PrependHook(FindAo("A", "Int32", "Int32"), AddHook("HookSetRoomPlayerCountAndScore", FuncN(tsInt, tsInt, tsBool)));
    PrependHook(FindAo("F"), AddHook("HookGetIdInRoom", FuncN(tsInt)));
    PrependHook(FindAo("A", "Byte", "Byte[]", "Int32", "Boolean", "Int32"),
        AddHook("HookOpRaiseEvent", FuncN(tsByte, tsBytes, tsInt, tsBool, tsInt, tsBool)));
    PrependHook(FindAo("A", "Byte[]"), AddHook("HookSetLocalPlayerData", ActionN(tsBytes)));
    PrependHook(FindAo("f"), AddHook("HookGetLocalPlayer", FuncN(tAm)));
    var mGetPlayers = FindAo("G");
    PrependHook(mGetPlayers, AddHook("HookGetPlayersInRoom", FuncN(mGetPlayers.ReturnType)));
    PrependHook(FindAo("g"), AddHook("HookGetCurrentRoom", FuncN(tAn)));
}

static void PatchZwAvRace(ModuleDefinition mod)
{
    var tZw = mod.Types.First(t => t.FullName == "Z.ZW");
    var mAv = tZw.Methods.First(m => m.Name == "aV" && m.Parameters.Count == 0 && m.ReturnType.FullName == "System.Boolean");
    var fldCtp = tZw.Fields.First(f => f.Name == "cTP");

    var tTask = typeof(System.Threading.Tasks.Task);
    var tTaskOpen = typeof(System.Threading.Tasks.Task<>);
    var taskBoolOpen = mod.ImportReference(tTaskOpen);
    var taskBoolRef = new GenericInstanceType(taskBoolOpen);
    taskBoolRef.GenericArguments.Add(mod.TypeSystem.Boolean);

    var getIsCompleted = mod.ImportReference(tTask.GetProperty("IsCompleted")!.GetMethod!);
    var getIsFaulted = mod.ImportReference(tTask.GetProperty("IsFaulted")!.GetMethod!);
    var getIsCanceled = mod.ImportReference(tTask.GetProperty("IsCanceled")!.GetMethod!);
    var getResult = new MethodReference("get_Result", taskBoolOpen.GenericParameters[0], taskBoolRef) { HasThis = true };

    mAv.Body.SimplifyMacros();
    mAv.Body.InitLocals = true;
    var vTb = new VariableDefinition(taskBoolRef);
    mAv.Body.Variables.Add(vTb);

    var il = mAv.Body.GetILProcessor();
    var first = mAv.Body.Instructions[0];

    // if (cTP is Task<bool> tb && tb.IsCompleted && !tb.IsFaulted && !tb.IsCanceled && tb.Result) return false;
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldCtp));
    il.InsertBefore(first, il.Create(OpCodes.Isinst, taskBoolRef));
    il.InsertBefore(first, il.Create(OpCodes.Stloc, vTb));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vTb));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vTb));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, getIsCompleted));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vTb));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, getIsFaulted));
    il.InsertBefore(first, il.Create(OpCodes.Brtrue, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vTb));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, getIsCanceled));
    il.InsertBefore(first, il.Create(OpCodes.Brtrue, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldloc, vTb));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, getResult));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Ret));

    mAv.Body.OptimizeMacros();
}

static void PatchOgNullRoomGuard(ModuleDefinition mod)
{
    var tOg = mod.Types.First(t => t.FullName == "o.oG");
    var mUpdate = tOg.Methods.First(m =>
        m.Name == "A" &&
        m.Parameters.Count == 1 &&
        m.Parameters[0].ParameterType.Name == "GameTime");

    mUpdate.Body.SimplifyMacros();
    var insns = mUpdate.Body.Instructions;
    int patched = 0;

    for (int i = 0; i + 3 < insns.Count; i++)
    {
        if (insns[i].OpCode == OpCodes.Callvirt &&
            insns[i].Operand is MethodReference mr &&
            mr.DeclaringType.FullName == "e.eT" &&
            mr.Name == "c" &&
            insns[i + 1].OpCode == OpCodes.Ldfld &&
            insns[i + 1].Operand is FieldReference fr &&
            fr.DeclaringType.FullName == "e.eq" &&
            fr.Name == "aaI" &&
            insns[i + 3].OpCode == OpCodes.Beq &&
            insns[i + 3].Operand is Instruction targetAfterBlock)
        {
            var il = mUpdate.Body.GetILProcessor();
            var ldfldAaI = insns[i + 1];
            il.InsertBefore(ldfldAaI, il.Create(OpCodes.Dup));
            il.InsertBefore(ldfldAaI, il.Create(OpCodes.Brtrue, ldfldAaI));
            il.InsertBefore(ldfldAaI, il.Create(OpCodes.Pop));
            il.InsertBefore(ldfldAaI, il.Create(OpCodes.Br, targetAfterBlock));
            patched++;
            break;
        }
    }

    if (patched == 0)
        throw new Exception("Failed to locate ER.C().c().aaI guard site in o.oG.A(GameTime)");

    mUpdate.Body.OptimizeMacros();
}

static void PatchGjContentLengthClamp(ModuleDefinition mod)
{
    var tGj = mod.Types.First(t => t.FullName == "G.GJ");
    var mA = tGj.Methods.First(m => m.Name == "a" && m.Parameters.Count == 0 && m.ReturnType.FullName == "System.Void");

    mA.Body.SimplifyMacros();
    var insns = mA.Body.Instructions;
    int patched = 0;

    for (int i = 1; i < insns.Count; i++)
    {
        if (insns[i].OpCode == OpCodes.Newobj &&
            insns[i].Operand is MethodReference mr &&
            mr.DeclaringType.FullName == "System.IO.MemoryStream" &&
            mr.Parameters.Count == 1 &&
            mr.Parameters[0].ParameterType.FullName == "System.Int32")
        {
            var il = mA.Body.GetILProcessor();
            var ctorIns = insns[i];
            il.InsertBefore(ctorIns, il.Create(OpCodes.Dup));
            il.InsertBefore(ctorIns, il.Create(OpCodes.Ldc_I4_0));
            il.InsertBefore(ctorIns, il.Create(OpCodes.Bge, ctorIns));
            il.InsertBefore(ctorIns, il.Create(OpCodes.Pop));
            il.InsertBefore(ctorIns, il.Create(OpCodes.Ldc_I4_0));
            patched++;
            break;
        }
    }

    if (patched == 0)
        throw new Exception("Failed to locate new MemoryStream(int) in G.GJ.a()");

    mA.Body.OptimizeMacros();
}

static bool TryGetLdcI4(Instruction ins, out int val)
{
    val = 0;
    if (ins.OpCode == OpCodes.Ldc_I4) { val = (int)ins.Operand; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_S) { val = Convert.ToInt32(ins.Operand); return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_0) { val = 0; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_1) { val = 1; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_2) { val = 2; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_3) { val = 3; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_4) { val = 4; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_5) { val = 5; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_6) { val = 6; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_7) { val = 7; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_8) { val = 8; return true; }
    if (ins.OpCode == OpCodes.Ldc_I4_M1) { val = -1; return true; }
    return false;
}

static void PatchFnaGameTickSleep(ModuleDefinition fnaMod)
{
    var tGame = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Game");
    var mTick = tGame.Methods.First(m => m.Name == "Tick" && m.Parameters.Count == 0);

    mTick.Body.SimplifyMacros();
    var il = mTick.Body.GetILProcessor();
    var insns = mTick.Body.Instructions;
    int patched = 0;

    for (int i = 0; i < insns.Count; i++)
    {
        if (insns[i].OpCode == OpCodes.Call &&
            insns[i].Operand is MethodReference mr &&
            mr.DeclaringType.FullName == "System.Threading.Thread" &&
            mr.Name == "Sleep" &&
            mr.Parameters.Count == 1)
        {
            var sleepCall = insns[i];
            il.InsertBefore(sleepCall, il.Create(OpCodes.Dup));
            il.InsertBefore(sleepCall, il.Create(OpCodes.Ldc_I4_1));
            il.InsertBefore(sleepCall, il.Create(OpCodes.Bge, sleepCall));
            il.InsertBefore(sleepCall, il.Create(OpCodes.Pop));
            il.InsertBefore(sleepCall, il.Create(OpCodes.Ldc_I4_1));
            patched++;
            i += 5;
        }
    }

    if (patched == 0)
        throw new Exception("Failed to find Thread.Sleep in Game.Tick()");

    mTick.Body.OptimizeMacros();
}

static void PatchFnaInvalidateDepthOnRtSwitch(ModuleDefinition fnaMod)
{
    var tGlDev = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Graphics.OpenGLDevice");
    var mSetRt = tGlDev.Methods.First(m => m.Name == "SetRenderTargets" && m.Parameters.Count == 3);

    var fldSupportsInv = tGlDev.Fields.First(f => f.Name == "supportsFBOInvalidation");
    var fldRtBound = tGlDev.Fields.First(f => f.Name == "renderTargetBound");
    var fldCurRb = tGlDev.Fields.First(f => f.Name == "currentRenderbuffer");
    var fldTargetFbo = tGlDev.Fields.First(f => f.Name == "targetFramebuffer");
    var fldGlInv = tGlDev.Fields.First(f => f.Name == "glInvalidateFramebuffer");
    var fldDrawBufs = tGlDev.Fields.First(f => f.Name == "drawBuffersArray");
    var fldAttach = tGlDev.Fields.First(f => f.Name == "attachments");
    var fldCurDepthFmt = tGlDev.Fields.First(f => f.Name == "currentDepthStencilFormat");

    var mBindFbo = tGlDev.Methods.First(m => m.Name == "BindFramebuffer" && m.Parameters.Count == 1);
    var tInvDel = fldGlInv.FieldType.Resolve();
    var mInvInvoke = tInvDel.Methods.First(m => m.Name == "Invoke");
    var mIntPtrAdd = fnaMod.ImportReference(typeof(IntPtr).GetMethod("Add", new[] { typeof(IntPtr), typeof(int) })!);

    mSetRt.Body.SimplifyMacros();
    var il = mSetRt.Body.GetILProcessor();
    var first = mSetRt.Body.Instructions[0];

    // if (this.supportsFBOInvalidation && this.renderTargetBound && this.currentRenderbuffer != 0u)
    // {
    //     this.BindFramebuffer(this.targetFramebuffer);
    //     this.glInvalidateFramebuffer(
    //         GL_FRAMEBUFFER (36160),
    //         (this.currentDepthStencilFormat == Depth24Stencil8 (3)) ? 2 : 1,
    //         IntPtr.Add(this.drawBuffersArray, this.attachments.Length * 4));
    // }
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldSupportsInv));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldRtBound));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldCurRb));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Beq, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldGlInv));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldTargetFbo));
    il.InsertBefore(first, il.Create(OpCodes.Call, mBindFbo));

    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldGlInv));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4, 36160)); // GL_FRAMEBUFFER

    var lblTwo = il.Create(OpCodes.Ldc_I4_2);
    var lblPushPtr = il.Create(OpCodes.Ldarg_0);
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldCurDepthFmt));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_3)); // DepthFormat.Depth24Stencil8
    il.InsertBefore(first, il.Create(OpCodes.Beq, lblTwo));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_1));
    il.InsertBefore(first, il.Create(OpCodes.Br, lblPushPtr));
    il.InsertBefore(first, lblTwo);
    il.InsertBefore(first, lblPushPtr);

    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldDrawBufs));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldAttach));
    il.InsertBefore(first, il.Create(OpCodes.Ldlen));
    il.InsertBefore(first, il.Create(OpCodes.Conv_I4));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_4));
    il.InsertBefore(first, il.Create(OpCodes.Mul));
    il.InsertBefore(first, il.Create(OpCodes.Call, mIntPtrAdd));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, mInvInvoke));

    mSetRt.Body.OptimizeMacros();
}

static void PatchAndroidGraphicsSettings(ModuleDefinition mod)
{
    // 1. Expose c.cV fields & inject AndroidApplyGraphicsOverrides hook in c.cV.a(B, bool)
    var tCv = mod.Types.First(t => t.FullName == "c.cV");
    tCv.IsPublic = true;
    foreach (var fname in new[] { "oQ", "PB", "Pb", "Py" })
    {
        var f = tCv.Fields.First(x => x.Name == fname);
        f.IsPrivate = false;
        f.IsFamily = false;
        f.IsAssembly = false;
        f.IsPublic = true;
    }

    var fldUiMsaa = new FieldDefinition("AndroidUiMsaa", FieldAttributes.Public | FieldAttributes.Static, mod.TypeSystem.Int32);
    tCv.Fields.Add(fldUiMsaa);

    var act1Type = MakeCoreDelegateType(mod, isFunc: false, mod.TypeSystem.Object);
    var fldApplyHook = new FieldDefinition("AndroidApplyGraphicsOverrides", FieldAttributes.Public | FieldAttributes.Static, act1Type);
    tCv.Fields.Add(fldApplyHook);
    var mInvokeAct1 = ImportGenericInvoke(mod, act1Type);

    var mApplyPreset = tCv.Methods.First(m =>
        m.Name == "a" && m.Parameters.Count == 2 &&
        m.Parameters[0].ParameterType.Name == "B" &&
        m.Parameters[1].ParameterType.FullName == "System.Boolean");
    mApplyPreset.Body.SimplifyMacros();
    {
        var insns = mApplyPreset.Body.Instructions;
        Instruction? pyLdarg0 = null;
        for (int i = 0; i + 1 < insns.Count; i++)
        {
            if (insns[i].OpCode == OpCodes.Ldarg &&
                insns[i + 1].OpCode == OpCodes.Ldfld &&
                insns[i + 1].Operand is FieldReference fr &&
                fr.Name == "Py")
            {
                pyLdarg0 = insns[i];
                break;
            }
        }
        if (pyLdarg0 == null)
            throw new Exception("Failed to find `if (!Py)` in c.cV.a(B, bool)");

        var il = mApplyPreset.Body.GetILProcessor();
        var hookStart = il.Create(OpCodes.Ldsfld, fldApplyHook);
        il.InsertBefore(pyLdarg0, hookStart);
        il.InsertBefore(pyLdarg0, il.Create(OpCodes.Brfalse, pyLdarg0));
        il.InsertBefore(pyLdarg0, il.Create(OpCodes.Ldsfld, fldApplyHook));
        il.InsertBefore(pyLdarg0, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(pyLdarg0, il.Create(OpCodes.Callvirt, mInvokeAct1));

        // Redirect all if/else-if end branches that previously jumped to pyLdarg0 so they execute our hook too!
        foreach (var ins in insns)
        {
            if (ins.Operand == pyLdarg0 && ins != hookStart && ins.Previous != hookStart)
            {
                ins.Operand = hookStart;
            }
        }
    }
    mApplyPreset.Body.OptimizeMacros();

    // 2. Change ox and oy RenderTargetUsage from PreserveContents(2) to DiscardContents(0) in c.cV.l()
    var mRebuildRts = tCv.Methods.First(m => m.Name == "l" && m.Parameters.Count == 0 && !m.IsStatic);
    {
        var insns = mRebuildRts.Body.Instructions;
        int rtUsageChanged = 0;
        for (int i = 2; i < insns.Count; i++)
        {
            if (insns[i].OpCode == OpCodes.Newobj &&
                insns[i].Operand is MethodReference mr &&
                mr.DeclaringType.Name == "RenderTarget2D" &&
                i + 1 < insns.Count &&
                insns[i + 1].OpCode == OpCodes.Stfld &&
                insns[i + 1].Operand is FieldReference targetFld &&
                (targetFld.Name == "ox" || targetFld.Name == "oy") &&
                TryGetLdcI4(insns[i - 1], out int rtuVal) && rtuVal == 2)
            {
                insns[i - 1].OpCode = OpCodes.Ldc_I4_0;
                insns[i - 1].Operand = null;
                rtUsageChanged++;
            }
        }
        if (rtUsageChanged != 2)
            throw new Exception($"Expected 2 DiscardContents RT changes in c.cV.l(), got {rtUsageChanged}");
    }

    // 3. Patch d.ds.a() UI RenderTarget vY: replace hardcoded 4x MSAA with cV.AndroidUiMsaa, and PreserveContents(2) -> DiscardContents(0)
    var tDs = mod.Types.First(t => t.FullName == "d.ds");
    var mDsRebuild = tDs.Methods.First(m => m.Name == "a" && m.Parameters.Count == 0 && !m.IsStatic);
    {
        var insns = mDsRebuild.Body.Instructions;
        bool patchedDs = false;
        for (int i = 3; i < insns.Count; i++)
        {
            if (insns[i].OpCode == OpCodes.Newobj &&
                insns[i].Operand is MethodReference mr &&
                mr.DeclaringType.Name == "RenderTarget2D" &&
                TryGetLdcI4(insns[i - 2], out int msVal) && msVal == 4 &&
                TryGetLdcI4(insns[i - 1], out int usageVal) && usageVal == 2)
            {
                insns[i - 2].OpCode = OpCodes.Ldsfld;
                insns[i - 2].Operand = fldUiMsaa;
                insns[i - 1].OpCode = OpCodes.Ldc_I4_0;
                insns[i - 1].Operand = null;
                patchedDs = true;
                break;
            }
        }
        if (!patchedDs)
            throw new Exception("Failed to patch RenderTarget2D in d.ds.a()");
    }

    // 4. Hook z.zB.ac() (Graphics settings menu) so AndroidBuildGraphicsMenu(this, od) adds native MSAA & Shadows buttons
    var tZb = mod.Types.First(t => t.FullName == "z.zB");
    tZb.IsPublic = true;
    var act2Type = MakeCoreDelegateType(mod, isFunc: false, mod.TypeSystem.Object, mod.TypeSystem.Object);
    var fldMenuHook = new FieldDefinition("AndroidBuildGraphicsMenu", FieldAttributes.Public | FieldAttributes.Static, act2Type);
    tZb.Fields.Add(fldMenuHook);
    var mInvokeAct2 = ImportGenericInvoke(mod, act2Type);

    var mZbAc = tZb.Methods.First(m => m.Name == "ac" && m.Parameters.Count == 0);
    mZbAc.Body.SimplifyMacros();
    {
        var insns = mZbAc.Body.Instructions;
        VariableDefinition? odVar = null;
        Instruction? callOdA = null;
        for (int i = 0; i + 1 < insns.Count; i++)
        {
            if (insns[i].OpCode == OpCodes.Newobj &&
                insns[i].Operand is MethodReference mr &&
                mr.DeclaringType.FullName == "o.od" &&
                insns[i + 1].OpCode == OpCodes.Stloc &&
                insns[i + 1].Operand is VariableDefinition vd)
            {
                odVar = vd;
            }
            if ((insns[i].OpCode == OpCodes.Callvirt || insns[i].OpCode == OpCodes.Call) &&
                insns[i].Operand is MethodReference mr2 &&
                mr2.DeclaringType.FullName == "o.od" &&
                mr2.Name == "A" &&
                mr2.Parameters.Count == 1 &&
                mr2.Parameters[0].ParameterType.FullName == "Y.YZ")
            {
                callOdA = insns[i];
                break;
            }
        }
        if (odVar == null || callOdA == null)
            throw new Exception("Failed to locate o.od / od.A(YZ) in z.zB.ac()");

        var il = mZbAc.Body.GetILProcessor();
        var afterCall = callOdA.Next;
        il.InsertAfter(callOdA, il.Create(OpCodes.Callvirt, mInvokeAct2));
        var insCallHook = callOdA.Next;
        il.InsertBefore(insCallHook, il.Create(OpCodes.Ldsfld, fldMenuHook));
        il.InsertBefore(insCallHook, il.Create(OpCodes.Brfalse, afterCall));
        il.InsertBefore(insCallHook, il.Create(OpCodes.Ldsfld, fldMenuHook));
        il.InsertBefore(insCallHook, il.Create(OpCodes.Ldarg_0));
        il.InsertBefore(insCallHook, il.Create(OpCodes.Ldloc, odVar));
    }
    mZbAc.Body.OptimizeMacros();

    // 5. Hook D.DE.c() (2D ESC -> Settings -> Graphics menu) so AndroidBuild2DGraphicsMenu(this, this.Qr) binds MSAA & Shadows
    var tDe = mod.Types.First(t => t.FullName == "D.DE");
    tDe.IsPublic = true;
    var tDd = mod.Types.First(t => t.FullName == "D.Dd");
    tDd.IsPublic = true;
    var tYx = mod.Types.First(t => t.FullName == "y.yX");
    tYx.IsPublic = true;
    var tYi = mod.Types.First(t => t.FullName == "Y.YI");
    tYi.IsPublic = true;

    var fldQr = tDe.Fields.First(f => f.Name == "Qr");
    fldQr.IsPrivate = false;
    fldQr.IsFamily = false;
    fldQr.IsAssembly = false;
    fldQr.IsPublic = true;

    var fld2DMenuHook = new FieldDefinition("AndroidBuild2DGraphicsMenu", FieldAttributes.Public | FieldAttributes.Static, act2Type);
    tDe.Fields.Add(fld2DMenuHook);

    var mDeC = tDe.Methods.First(m => m.Name == "c" && m.Parameters.Count == 0 && !m.IsStatic);
    mDeC.Body.SimplifyMacros();
    {
        var il = mDeC.Body.GetILProcessor();
        var rets = mDeC.Body.Instructions.Where(ins => ins.OpCode == OpCodes.Ret).ToList();
        if (rets.Count == 0)
            throw new Exception("Failed to find Ret in D.DE.c()");

        foreach (var ret in rets)
        {
            var hookStart = il.Create(OpCodes.Ldsfld, fld2DMenuHook);
            il.InsertBefore(ret, hookStart);
            il.InsertBefore(ret, il.Create(OpCodes.Brfalse, ret));
            il.InsertBefore(ret, il.Create(OpCodes.Ldsfld, fld2DMenuHook));
            il.InsertBefore(ret, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(ret, il.Create(OpCodes.Ldarg_0));
            il.InsertBefore(ret, il.Create(OpCodes.Ldfld, fldQr));
            il.InsertBefore(ret, il.Create(OpCodes.Callvirt, mInvokeAct2));

            foreach (var ins in mDeC.Body.Instructions)
            {
                if (ins.Operand == ret && ins != hookStart && ins.Previous != hookStart)
                {
                    ins.Operand = hookStart;
                }
            }
        }
    }
    mDeC.Body.OptimizeMacros();
}

static void PatchAndroidTextInput(ModuleDefinition mod, TypeDefinition tEos)
{
    // 1. Hook x.xH.A(string, string, bool, int, Action<bool, string>) -> calls xH.AndroidShowTextInput(...)
    var mShowKb = tEos.Methods.First(m =>
        m.Name == "A" &&
        m.ReturnType.FullName == "System.Boolean" &&
        m.Parameters.Count == 5 &&
        m.Parameters[0].ParameterType.FullName == "System.String" &&
        m.Parameters[1].ParameterType.FullName == "System.String" &&
        m.Parameters[2].ParameterType.FullName == "System.Boolean" &&
        m.Parameters[3].ParameterType.FullName == "System.Int32");

    var cbType = mShowKb.Parameters[4].ParameterType; // Action<bool, string>
    var hookDelType = MakeCoreDelegateType(
        mod,
        isFunc: true,
        mod.TypeSystem.String,
        mod.TypeSystem.String,
        mod.TypeSystem.Boolean,
        mod.TypeSystem.Int32,
        cbType,
        mod.TypeSystem.Boolean);
    var fldShowKb = new FieldDefinition("AndroidShowTextInput", FieldAttributes.Public | FieldAttributes.Static, hookDelType);
    tEos.Fields.Add(fldShowKb);
    var invokeRef = ImportGenericInvoke(mod, hookDelType);

    {
        var il = mShowKb.Body.GetILProcessor();
        mShowKb.Body.Instructions.Clear();
        mShowKb.Body.ExceptionHandlers.Clear();
        mShowKb.Body.Variables.Clear();

        var lblFalse = il.Create(OpCodes.Ldc_I4_0);
        il.Append(il.Create(OpCodes.Ldsfld, fldShowKb));
        il.Append(il.Create(OpCodes.Brfalse, lblFalse));
        il.Append(il.Create(OpCodes.Ldsfld, fldShowKb));
        il.Append(il.Create(OpCodes.Ldarg_1));
        il.Append(il.Create(OpCodes.Ldarg_2));
        il.Append(il.Create(OpCodes.Ldarg_3));
        il.Append(il.Create(OpCodes.Ldarg, mShowKb.Parameters[3]));
        il.Append(il.Create(OpCodes.Ldarg, mShowKb.Parameters[4]));
        il.Append(il.Create(OpCodes.Callvirt, invokeRef));
        il.Append(il.Create(OpCodes.Ret));
        il.Append(lblFalse);
        il.Append(il.Create(OpCodes.Ret));
    }

    // 2. Patch a.A.aAT.a(ES, aAy): bypass `!(P_1.BG() is oi)` guard so keyboard/touch players also open Android keyboard dialog
    var tAat = mod.Types.First(t => t.FullName == "a.A.aAT");
    var mEnterInput = tAat.Methods.First(m =>
        m.Name == "a" &&
        m.Parameters.Count == 2 &&
        m.Parameters[0].ParameterType.Name == "ES" &&
        m.Parameters[1].ParameterType.Name == "aAy");

    mEnterInput.Body.SimplifyMacros();
    var insns = mEnterInput.Body.Instructions;
    bool patchedGuard = false;
    for (int i = 0; i + 1 < insns.Count; i++)
    {
        if (insns[i].OpCode == OpCodes.Isinst &&
            insns[i].Operand is TypeReference tr &&
            tr.Name == "oi" &&
            (insns[i + 1].OpCode == OpCodes.Brfalse || insns[i + 1].OpCode == OpCodes.Brfalse_S))
        {
            insns[i].OpCode = OpCodes.Pop;
            insns[i].Operand = null;
            insns[i + 1].OpCode = OpCodes.Nop;
            insns[i + 1].Operand = null;
            patchedGuard = true;
            break;
        }
    }
    if (!patchedGuard)
        throw new Exception("Failed to find `isinst oi; brfalse` guard in a.a.aAT.a(ES, aAy)");
    mEnterInput.Body.OptimizeMacros();
}

static void PatchAndroidClearPingsHook(ModuleDefinition mod)
{
    var tAay = mod.Types.First(t => t.FullName == "a.A.aAy");
    tAay.IsPublic = true;
    var fldDgs = tAay.Fields.First(f => f.Name == "Dgs");

    var act1Type = MakeCoreDelegateType(mod, isFunc: false, mod.TypeSystem.Object);
    var fldTickDgs = new FieldDefinition("AndroidTickDgs", FieldAttributes.Public | FieldAttributes.Static, act1Type);
    tAay.Fields.Add(fldTickDgs);
    var mInvokeAct1 = ImportGenericInvoke(mod, act1Type);

    var mS = tAay.Methods.First(m =>
        !m.IsStatic &&
        m.Name == "S" &&
        m.Parameters.Count == 1 &&
        m.Parameters[0].ParameterType.Name == "ES");

    mS.Body.SimplifyMacros();
    var il = mS.Body.GetILProcessor();
    var first = mS.Body.Instructions[0];

    // At start of aAy.S(ES): if (AndroidTickDgs != null && this.Dgs != null) AndroidTickDgs(this.Dgs);
    il.InsertBefore(first, il.Create(OpCodes.Ldsfld, fldTickDgs));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldDgs));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
    il.InsertBefore(first, il.Create(OpCodes.Ldsfld, fldTickDgs));
    il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(first, il.Create(OpCodes.Ldfld, fldDgs));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, mInvokeAct1));

    mS.Body.OptimizeMacros();
}

static void PatchSkipSpotlightHints(ModuleDefinition mod)
{
    var tYh = mod.Types.First(t => t.FullName == "Y.Yh");
    var fldCda = tYh.Fields.First(f => f.Name == "cdA");
    var mInit = tYh.Methods.First(m =>
        !m.IsStatic &&
        m.Name == "C" &&
        m.Parameters.Count == 1 &&
        m.Parameters[0].ParameterType.Name == "ES");

    var il = mInit.Body.GetILProcessor();
    mInit.Body.Instructions.Clear();
    mInit.Body.ExceptionHandlers.Clear();
    mInit.Body.Variables.Clear();
    il.Append(il.Create(OpCodes.Ldarg_0));
    il.Append(il.Create(OpCodes.Ldc_I4_0));
    il.Append(il.Create(OpCodes.Stfld, fldCda));
    il.Append(il.Create(OpCodes.Ret));
}

static void PatchFnaBackgroundBeginDraw(ModuleDefinition fnaMod)
{
    var tGame = fnaMod.Types.First(t => t.FullName == "Microsoft.Xna.Framework.Game");
    var mTick = tGame.Methods.First(m => m.Name == "Tick" && m.Parameters.Count == 0);
    var mSleepRef = mTick.Body.Instructions
        .Where(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference mr && mr.Name == "Sleep" && mr.Parameters.Count == 1)
        .Select(i => (MethodReference)i.Operand)
        .First();

    var mBeginDraw = tGame.Methods.First(m => m.Name == "BeginDraw" && m.Parameters.Count == 0);

    var funcBoolType = MakeCoreDelegateType(fnaMod, isFunc: true, fnaMod.TypeSystem.Boolean);
    var fldSuppress = new FieldDefinition("AndroidShouldSuppressDraw", FieldAttributes.Public | FieldAttributes.Static, funcBoolType);
    tGame.Fields.Add(fldSuppress);
    var mInvokeFuncBool = ImportGenericInvoke(fnaMod, funcBoolType);

    mBeginDraw.Body.SimplifyMacros();
    var il = mBeginDraw.Body.GetILProcessor();
    var first = mBeginDraw.Body.Instructions[0];

    il.InsertBefore(first, il.Create(OpCodes.Ldsfld, fldSuppress));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
    il.InsertBefore(first, il.Create(OpCodes.Ldsfld, fldSuppress));
    il.InsertBefore(first, il.Create(OpCodes.Callvirt, mInvokeFuncBool));
    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4, 16));
    il.InsertBefore(first, il.Create(OpCodes.Call, mSleepRef));
    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
    il.InsertBefore(first, il.Create(OpCodes.Ret));

    mBeginDraw.Body.OptimizeMacros();
}

static void PatchAndroidDynamicInput(ModuleDefinition mod)
{
    static void MakeFieldPublic(TypeDefinition t, string name)
    {
        var fld = t.Fields.First(f => f.Name == name);
        fld.IsPrivate = false;
        fld.IsFamily = false;
        fld.IsAssembly = false;
        fld.IsPublic = true;
    }

    var tFb = mod.Types.First(t => t.FullName == "F.FB");
    tFb.IsPublic = true;
    MakeFieldPublic(tFb, "abT");
    MakeFieldPublic(tFb, "abu");
    MakeFieldPublic(tFb, "abV");
    MakeFieldPublic(tFb, "abv");

    var tOi = mod.Types.First(t => t.FullName == "o.oi");
    tOi.IsPublic = true;
    MakeFieldPublic(tOi, "BPW");
    var mOiG = tOi.Methods.First(m => m.Name == "G" && m.Parameters.Count == 0 && !m.IsStatic);
    mOiG.IsPrivate = false;
    mOiG.IsFamily = false;
    mOiG.IsAssembly = false;
    mOiG.IsPublic = true;

    var tDh = mod.Types.First(t => t.FullName == "D.Dh");
    tDh.IsPublic = true;

    var act1Type = MakeCoreDelegateType(mod, isFunc: false, mod.TypeSystem.Object);
    var fldAfterPoll = new FieldDefinition("AndroidAfterInputPoll", FieldAttributes.Public | FieldAttributes.Static, act1Type);
    tFb.Fields.Add(fldAfterPoll);
    var mInvokeAct1 = ImportGenericInvoke(mod, act1Type);

    var mFbA = tFb.Methods.First(m =>
        !m.IsStatic &&
        m.Name == "A" &&
        m.Parameters.Count == 1 &&
        m.Parameters[0].ParameterType.FullName == "Microsoft.Xna.Framework.GameTime");

    mFbA.Body.SimplifyMacros();
    var insns = mFbA.Body.Instructions;
    Instruction? ldargAbx = null;
    for (int i = 1; i < insns.Count; i++)
    {
        if (insns[i].OpCode == OpCodes.Ldfld &&
            insns[i].Operand is FieldReference fr &&
            fr.Name == "abX" &&
            (insns[i - 1].OpCode == OpCodes.Ldarg_0 ||
             (insns[i - 1].OpCode == OpCodes.Ldarg && Equals(insns[i - 1].Operand, mFbA.Body.ThisParameter))))
        {
            ldargAbx = insns[i - 1];
            break;
        }
    }
    if (ldargAbx == null)
        throw new Exception("Failed to find `ldarg.0; ldfld abX` in F.FB.A(GameTime)");

    var il = mFbA.Body.GetILProcessor();
    // Preserve ldargAbx object as NOP so any leave/branch/ExceptionHandler.HandlerEnd targeting it enters our hook cleanly.
    ldargAbx.OpCode = OpCodes.Nop;
    ldargAbx.Operand = null;

    var origLdarg = il.Create(OpCodes.Ldarg_0);
    il.InsertAfter(ldargAbx, origLdarg);
    il.InsertBefore(origLdarg, il.Create(OpCodes.Ldsfld, fldAfterPoll));
    il.InsertBefore(origLdarg, il.Create(OpCodes.Brfalse, origLdarg));
    il.InsertBefore(origLdarg, il.Create(OpCodes.Ldsfld, fldAfterPoll));
    il.InsertBefore(origLdarg, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(origLdarg, il.Create(OpCodes.Callvirt, mInvokeAct1));

    mFbA.Body.OptimizeMacros();
}
