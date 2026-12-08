using System;
using System.IO;
using System.Reflection;

string exePath = @"C:\Program Files\Epic Games\Unrailed\newRoot\UnrailedGameEpic.exe";
string outPath = @"C:\Mobile Ports\unrailed-android\extracted\UnrailedGame.unpacked.dll";

Assembly asm = Assembly.LoadFrom(exePath);
Type classA = asm.GetType("A.A", throwOnError: true)!;
Type classa = asm.GetType("A.a", throwOnError: true)!;

FieldInfo? b64Field = null;
foreach (var f in classA.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
{
    if (f.FieldType == typeof(string))
        b64Field = f;
}
if (b64Field == null)
    throw new Exception("Base64 field not found");

string b64 = (string)b64Field.GetValue(null)!;
byte[] encrypted = Convert.FromBase64String(b64);

MethodInfo? decryptMethod = null;
foreach (var m in classa.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
{
    var p = m.GetParameters();
    if (p.Length == 1 && p[0].ParameterType == typeof(byte[]) && m.ReturnType == typeof(byte[]))
        decryptMethod = m;
}
if (decryptMethod == null)
    throw new Exception("Decrypt method not found");

byte[] unpacked = (byte[])decryptMethod.Invoke(null, new object[] { encrypted })!;
File.WriteAllBytes(outPath, unpacked);
Console.WriteLine($"Wrote {unpacked.Length} bytes to {outPath}");
Console.WriteLine($"Magic: {(char)unpacked[0]}{(char)unpacked[1]} (0x{unpacked[0]:X2} 0x{unpacked[1]:X2})");
