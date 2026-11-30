using System; using System.Linq; using System.Collections.Generic; using Mono.Cecil; using Mono.Cecil.Cil;
// Lists members an assembly uses from mscorlib/System/System.Core that the game's stripped copies lack.
// Usage: cecilcheck <assembly.dll> <game Managed dir>
class P { static void Main(string[] a) {
  if (a[0] == "fix") { Fix(a[1], a[2]); return; }
  var r = new DefaultAssemblyResolver(); foreach (var d in r.GetSearchDirectories()) r.RemoveSearchDirectory(d); r.AddSearchDirectory(a[1]);
  var m = ModuleDefinition.ReadModule(a[0], new ReaderParameters { AssemblyResolver = r });
  var bad = new SortedDictionary<string, SortedSet<string>>();
  foreach (var t in m.GetTypes()) foreach (var meth in t.Methods.Where(x => x.HasBody)) foreach (var ins in meth.Body.Instructions) {
    if (!(ins.Operand is MemberReference mr)) continue;
    var scope = (mr.DeclaringType ?? mr as TypeReference)?.Scope?.Name ?? "";
    if (!(scope.StartsWith("mscorlib") || scope=="System" || scope=="System.Core")) continue;
    object res = null; try { res = mr is MethodReference q ? (object)q.Resolve() : mr is FieldReference f ? f.Resolve() : (mr as TypeReference)?.Resolve(); } catch { }
    if (res == null) { var k = mr.FullName; if (!bad.ContainsKey(k)) bad[k] = new SortedSet<string>(); bad[k].Add(meth.FullName); }
  }
  foreach (var kv in bad) Console.WriteLine(kv.Key + "\n    <- " + string.Join("\n    <- ", kv.Value.Take(4)));
  Console.WriteLine(bad.Count + " missing");
}
// Mono.Cecil for the game's stripped mscorlib: ModuleWriter.Write references StrongNameKeyPair.get_PublicKey,
// which the game lacks, so the method fails to JIT. Strong naming is never used here: replace the call.
static void Fix(string input, string output) {
  var m = ModuleDefinition.ReadModule(input);
  int n = 0;
  foreach (var t in m.GetTypes()) foreach (var meth in t.Methods.Where(x => x.HasBody)) {
    var il = meth.Body.GetILProcessor();
    foreach (var ins in meth.Body.Instructions.ToList()) {
      if (ins.Operand is MethodReference q && q.DeclaringType.FullName == "System.Reflection.StrongNameKeyPair" && q.Name == "get_PublicKey") {
        ins.OpCode = OpCodes.Pop; ins.Operand = null;   // drop the key pair...
        il.InsertAfter(ins, il.Create(OpCodes.Ldnull)); // ...and push a null public key instead
        n++;
      }
    }
  }
  m.Assembly.Name.PublicKey = new byte[0]; m.Assembly.Name.HasPublicKey = false;
  m.Write(output);
  Console.WriteLine("patched " + n + " call(s) -> " + output);
}}
