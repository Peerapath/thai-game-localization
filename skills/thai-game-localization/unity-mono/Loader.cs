using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Unity Doorstop (winhttp.dll) calls Doorstop.Entrypoint.Start() before the game loads any managed code.
namespace Doorstop
{
    public static class Entrypoint
    {
        public static void Start()
        {
            XInvaderThai.Loader.Loader.Run();
        }
    }
}

namespace XInvaderThai.Loader
{
    // Drop-in loading, no installer and no changed game files: read the game's Assembly-CSharp.dll, add four
    // calls into XInvaderThai.Hooks in memory, and load that copy first. When Unity then asks Mono for
    // Assembly-CSharp it gets the copy that is already loaded. If anything fails, nothing is loaded and the
    // game runs untouched.
    internal static class Loader
    {
        private const string ModAssembly = "XInvaderThai";
        private static string _modDir;
        private static StreamWriter _log;

        private sealed class Hook
        {
            public string Type, Method, HookMethod;
            public bool ReturnsString;
        }

        private static readonly Hook[] Hooks =
        {
            new Hook { Type = "Infinity_mode_data_manager", Method = "Awake", HookMethod = "Init" },
            new Hook { Type = "Infinity_mode_data_manager", Method = "Get_langage_id", HookMethod = "LanguageColumn", ReturnsString = true },
            new Hook { Type = "Infinity_mode_data_manager", Method = "Return_language_code", HookMethod = "DialogueCode", ReturnsString = true },
            new Hook { Type = "Dialogue_localizer", Method = "Return_language_code", HookMethod = "DialogueCode", ReturnsString = true },
        };

        private static void Log(string message)
        {
            try
            {
                _log?.WriteLine(DateTime.Now.ToString("HH:mm:ss ") + message);
                _log?.Flush();
            }
            catch
            {
            }
        }

        internal static void Run()
        {
            try
            {
                _modDir = Path.GetDirectoryName(typeof(Loader).Assembly.Location);
                _log = new StreamWriter(new FileStream(Path.Combine(_modDir, "loader.log"), FileMode.Create, FileAccess.Write, FileShare.Read),
                    new UTF8Encoding(false));
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                string gameDir = Path.GetDirectoryName(_modDir);
                string dataDir = Directory.GetDirectories(gameDir, "*_Data").First();
                string managed = Path.Combine(dataDir, "Managed");
                Log("game " + gameDir);
                byte[] patched = Patch(Path.Combine(managed, "Assembly-CSharp.dll"), Path.Combine(_modDir, ModAssembly + ".dll"), managed);
                Assembly.Load(patched);
                Log("Assembly-CSharp patched in memory and loaded (" + patched.Length + " bytes)");
            }
            catch (Exception e)
            {
                Log("FAILED, game runs without the Thai mod: " + e);
            }
        }

        // Mono.Cecil and XInvaderThai live next to the loader, not in the game's Managed folder.
        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            if (name != "Mono.Cecil" && name != ModAssembly)
            {
                return null;
            }
            string path = Path.Combine(_modDir, name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        }

        private static ModuleDefinition Read(string path, string managed)
        {
            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(managed);
            resolver.AddSearchDirectory(_modDir);
            return ModuleDefinition.ReadModule(new MemoryStream(File.ReadAllBytes(path)),
                new ReaderParameters { AssemblyResolver = resolver, ReadingMode = ReadingMode.Immediate });
        }

        private static byte[] Patch(string gameDll, string modDll, string managed)
        {
            using (ModuleDefinition hooks = Read(modDll, managed))
            using (ModuleDefinition game = Read(gameDll, managed))
            {
                if (game.AssemblyReferences.Any(r => r.Name == ModAssembly))
                {
                    throw new InvalidOperationException("Assembly-CSharp.dll is already patched on disk (old installer?); verify the game files in Steam");
                }
                TypeDefinition hooksType = hooks.GetType("XInvaderThai.Hooks") ?? throw new InvalidOperationException("XInvaderThai.Hooks missing");
                foreach (Hook hook in Hooks)
                {
                    AddHook(game, hooksType, hook);
                }
                var output = new MemoryStream();
                game.Write(output);
                return output.ToArray();
            }
        }

        private static void AddHook(ModuleDefinition game, TypeDefinition hooksType, Hook hook)
        {
            TypeDefinition type = game.GetType(hook.Type) ?? throw new InvalidOperationException("game type not found: " + hook.Type);
            MethodDefinition[] found = type.Methods.Where(m => m.Name == hook.Method && m.HasBody &&
                (hook.ReturnsString
                    ? m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String" && m.ReturnType.FullName == "System.String"
                    : m.Parameters.Count == 0)).ToArray();
            if (found.Length != 1)
            {
                throw new InvalidOperationException($"{hook.Type}.{hook.Method}: expected one method, found {found.Length} (new game version?)");
            }
            MethodDefinition target = found[0];
            MethodReference call = game.ImportReference(hooksType.Methods.Single(m => m.Name == hook.HookMethod));
            ILProcessor il = target.Body.GetILProcessor();
            Instruction first = target.Body.Instructions[0];
            var added = new List<Instruction>();
            if (hook.ReturnsString)
            {
                // string r = Hooks.X(language); if (r != null) return r;
                Instruction pop = il.Create(OpCodes.Pop);
                added.Add(il.Create(target.IsStatic ? OpCodes.Ldarg_0 : OpCodes.Ldarg_1));
                added.Add(il.Create(OpCodes.Call, call));
                added.Add(il.Create(OpCodes.Dup));
                added.Add(il.Create(OpCodes.Brfalse, pop));
                added.Add(il.Create(OpCodes.Ret));
                added.Add(pop);
            }
            else
            {
                added.Add(il.Create(OpCodes.Call, call));
            }
            foreach (Instruction instruction in added)
            {
                il.InsertBefore(first, instruction);
            }
            target.Body.MaxStackSize = Math.Max(target.Body.MaxStackSize, 2);
            Log("hooked " + hook.Type + "." + hook.Method);
        }
    }
}
