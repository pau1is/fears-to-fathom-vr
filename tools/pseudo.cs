// Prints game methods as short pseudo-code (expressions folded, jumps as goto) - much faster to read than raw IL.
// Build:  csc -out:pseudo.exe -r:Mono.Cecil.dll tools\pseudo.cs      Run: pseudo.exe <Assembly-CSharp.dll> <type regex> [method regex]
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Pseudo
{
    static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> ts) { foreach (var t in ts) { yield return t; foreach (var n in All(t.NestedTypes)) yield return n; } }

    static void Main(string[] a)
    {
        var res = new DefaultAssemblyResolver();
        res.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(a[0])));
        var m = ModuleDefinition.ReadModule(a[0], new ReaderParameters { AssemblyResolver = res });
        var tr = new Regex(a[1]);
        var mr = a.Length > 2 ? new Regex(a[2]) : null;
        foreach (var t in All(m.Types))
        {
            if (!tr.IsMatch(t.FullName)) continue;
            Console.WriteLine("==== " + t.FullName + " : " + (t.BaseType != null ? t.BaseType.Name : ""));
            if (mr == null)
                foreach (var g in t.Fields.GroupBy(f => (f.IsStatic ? "static " : "") + f.FieldType.Name))
                    Console.WriteLine("  " + g.Key + ": " + string.Join(", ", g.Select(f => f.Name)));
            foreach (var me in t.Methods)
            {
                if (mr != null && !mr.IsMatch(me.Name)) continue;
                Console.WriteLine("  -- " + me.ReturnType.Name + " " + me.Name + "(" + string.Join(", ", me.Parameters.Select(p => p.ParameterType.Name + " " + p.Name)) + ")");
                if (me.HasBody) Body(me);
            }
        }
    }

    static string Neg(string s) { return "!(" + s + ")"; }

    static void Body(MethodDefinition me)
    {
        var st = new Stack<string>();
        var targets = new HashSet<Instruction>();
        foreach (var i in me.Body.Instructions)
        {
            var x = i.Operand as Instruction; if (x != null) targets.Add(x);
            var xs = i.Operand as Instruction[]; if (xs != null) foreach (var y in xs) targets.Add(y);
        }
        Func<string> pop = () => st.Count > 0 ? st.Pop() : "?";
        Action<string> put = s => Console.WriteLine("    " + s);
        Func<Instruction, string> lab = i => "L" + i.Offset.ToString("x");
        foreach (var i in me.Body.Instructions)
        {
            if (targets.Contains(i)) put(lab(i) + ":" + (st.Count > 0 ? "   // stack: " + string.Join(" ; ", st) : ""));
            string n = i.OpCode.Name; object o = i.Operand;
            if (n == "nop" || n.StartsWith("conv") || n == "volatile." || n == "constrained." || n == "readonly." || n == "castclass" || n.StartsWith("box") || n.StartsWith("unbox")) continue;
            if (n.StartsWith("ldarg")) { ParameterDefinition p = o as ParameterDefinition; if (p != null) { st.Push(p.Name); continue; } int k = n[n.Length - 1] - '0'; if (me.HasThis) k--; st.Push(k < 0 ? "this" : me.Parameters[k].Name); continue; }
            if (n.StartsWith("ldloc")) { st.Push(o != null ? "v" + ((VariableDefinition)o).Index : "v" + n[n.Length - 1]); continue; }
            if (n.StartsWith("stloc")) { put((o != null ? "v" + ((VariableDefinition)o).Index : "v" + n[n.Length - 1]) + " = " + pop()); continue; }
            if (n.StartsWith("starg")) { put(((ParameterDefinition)o).Name + " = " + pop()); continue; }
            if (n == "ldstr") { st.Push("\"" + o + "\""); continue; }
            if (n == "ldnull") { st.Push("null"); continue; }
            if (n.StartsWith("ldc")) { st.Push(o != null ? Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture) : (n.EndsWith("m1") ? "-1" : n[n.Length - 1].ToString())); continue; }
            if (n == "ldfld" || n == "ldflda") { string q = pop(); st.Push((q == "this" ? "" : q + ".") + ((FieldReference)o).Name); continue; }
            if (n == "ldsfld" || n == "ldsflda") { st.Push(((FieldReference)o).DeclaringType.Name + "." + ((FieldReference)o).Name); continue; }
            if (n == "stfld") { string v = pop(), q = pop(); put((q == "this" ? "" : q + ".") + ((FieldReference)o).Name + " = " + v); continue; }
            if (n == "stsfld") { put(((FieldReference)o).DeclaringType.Name + "." + ((FieldReference)o).Name + " = " + pop()); continue; }
            if (n == "dup") { string v = pop(); st.Push(v); st.Push(v); continue; }
            if (n == "pop") { put(pop()); continue; }
            if (n == "call" || n == "callvirt" || n == "newobj")
            {
                var r = (MethodReference)o; var args = new List<string>();
                for (int k = 0; k < r.Parameters.Count; k++) args.Insert(0, pop());
                string g = r is GenericInstanceMethod ? "<" + string.Join(",", ((GenericInstanceMethod)r).GenericArguments.Select(x => x.Name)) + ">" : "";
                string s;
                if (n == "newobj") s = "new " + r.DeclaringType.Name;
                else { string q = r.HasThis ? pop() : r.DeclaringType.Name; s = (q == "this" ? "" : q + ".") + r.Name; }
                if (r.Name.StartsWith("get_") && args.Count == 0) s = s.Replace("get_", "");
                else if (r.Name == "op_Implicit") s = args[0];
                else if (r.Name == "op_Equality") s = "(" + args[0] + " == " + args[1] + ")";
                else if (r.Name == "op_Inequality") s = "(" + args[0] + " != " + args[1] + ")";
                else if (r.Name.StartsWith("set_") && args.Count == 1) s = s.Replace("set_", "") + " = " + args[0];
                else s += g + "(" + string.Join(", ", args) + ")";
                if (r.ReturnType.FullName == "System.Void" && n != "newobj") put(s); else st.Push(s);
                continue;
            }
            string bn = n.Replace(".s", "").Replace(".un", "");
            string op = bn == "add" ? "+" : bn == "sub" ? "-" : bn == "mul" ? "*" : bn == "div" ? "/" : bn == "rem" ? "%" : bn == "and" ? "&" : bn == "or" ? "|" : bn == "ceq" || bn == "beq" ? "==" : bn == "cgt" || bn == "bgt" ? ">" : bn == "clt" || bn == "blt" ? "<" : bn == "bne" ? "!=" : bn == "bge" ? ">=" : bn == "ble" ? "<=" : null;
            if (op != null)
            {
                string y = pop(), x = pop(); string e = "(" + x + " " + op + " " + y + ")";
                if (o is Instruction) put("if " + e + " goto " + lab((Instruction)o)); else st.Push(e);
                continue;
            }
            if (bn == "brtrue") { put("if " + pop() + " goto " + lab((Instruction)o)); continue; }
            if (bn == "brfalse") { put("if " + Neg(pop()) + " goto " + lab((Instruction)o)); continue; }
            if (bn == "br" || bn == "leave") { put("goto " + lab((Instruction)o)); continue; }
            if (bn == "switch") { put("switch " + pop() + " " + string.Join(" ", ((Instruction[])o).Select(lab))); continue; }
            if (bn == "ret") { put("return" + (st.Count > 0 ? " " + pop() : "")); continue; }
            if (bn == "neg") { st.Push("-" + pop()); continue; }
            if (bn == "isinst") { st.Push(pop() + " as " + ((TypeReference)o).Name); continue; }
            if (bn == "newarr") { st.Push("new " + ((TypeReference)o).Name + "[" + pop() + "]"); continue; }
            if (bn == "ldlen") { st.Push(pop() + ".Length"); continue; }
            if (bn.StartsWith("ldelem")) { string x = pop(); st.Push(pop() + "[" + x + "]"); continue; }
            if (bn.StartsWith("stelem")) { string v = pop(), x = pop(), q = pop(); put(q + "[" + x + "] = " + v); continue; }
            if (bn.StartsWith("ldind")) continue;
            if (bn.StartsWith("stind")) { string v = pop(); put("*" + pop() + " = " + v); continue; }
            if (bn == "ldftn") { st.Push("&" + ((MethodReference)o).Name); continue; }
            if (bn == "initobj") { put(pop() + " = default"); continue; }
            put(n + " " + o);
        }
    }
}
