using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class PatchEZLights
{
    private const string ExpectedOriginalSha256 =
        "664523a701d11406ca627e536087dc1b65a7a6a68b158ab00e7444808cca8099";
    private const string ExpectedMvid = "0b6ee614-8279-4cbf-bbb0-8bea4b71a1a2";
    private const string PluginGuid = "ziglo.EZLights";

    public static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: PatchEZLights <original.dll> <candidate.dll>");
            return 2;
        }

        string sourcePath = Path.GetFullPath(args[0]);
        string candidatePath = Path.GetFullPath(args[1]);
        if (String.Equals(sourcePath, candidatePath, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("The candidate path must differ from the original path.");
            return 3;
        }
        if (File.Exists(candidatePath))
        {
            Console.Error.WriteLine("Refusing to replace an existing candidate.");
            return 4;
        }

        string actualSha256 = Sha256(sourcePath);
        if (!String.Equals(actualSha256, ExpectedOriginalSha256, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("The original DLL SHA-256 does not match the reviewed KKS package.");
            return 5;
        }

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(AssemblyDefinition).Assembly.Location));
        var reader = new ReaderParameters { AssemblyResolver = resolver, InMemory = true };
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(sourcePath, reader))
        {
            if (assembly.MainModule.Mvid.ToString() != ExpectedMvid)
            {
                Console.Error.WriteLine("The original DLL MVID does not match the reviewed KKS package.");
                return 6;
            }
            VerifyIdentity(assembly);
            Patch(assembly);
            Directory.CreateDirectory(Path.GetDirectoryName(candidatePath));
            assembly.Write(candidatePath);
        }

        VerifyCandidate(candidatePath);
        Console.WriteLine("Candidate SHA-256: " + Sha256(candidatePath));
        Console.WriteLine("Candidate patch sites: RequestOpen, Close, DrawSlider, DrawColorAndShowTarget");
        return 0;
    }

    private static void VerifyIdentity(AssemblyDefinition assembly)
    {
        TypeDefinition plugin = assembly.MainModule.GetType("EZLights.EZLightsPlugin");
        if (plugin == null)
            throw new InvalidDataException("Missing EZ Lights plugin type.");

        CustomAttribute identity = plugin.CustomAttributes.Single(attribute =>
            attribute.AttributeType.FullName == "BepInEx.BepInPlugin");
        if ((string)identity.ConstructorArguments[0].Value != PluginGuid ||
            (string)identity.ConstructorArguments[1].Value != "EZ Lights" ||
            (string)identity.ConstructorArguments[2].Value != "1.0.0")
            throw new InvalidDataException("Unexpected EZ Lights plugin identity.");

        if (!plugin.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == "BepInEx.BepInProcess" &&
            (string)attribute.ConstructorArguments[0].Value == "CharaStudio"))
            throw new InvalidDataException("The original plugin does not target CharaStudio.");

        if (!plugin.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == "BepInEx.BepInDependency" &&
            (string)attribute.ConstructorArguments[0].Value == "marco.kkapi"))
            throw new InvalidDataException("The hard KKSAPI dependency is missing.");
    }

    private static void Patch(AssemblyDefinition assembly)
    {
        ModuleDefinition module = assembly.MainModule;
        TypeDefinition panel = module.GetType("EZLights.LightQuickPanel");
        if (panel == null)
            throw new InvalidDataException("Missing LightQuickPanel type.");

        MethodDefinition requestOpen = Method(panel, "RequestOpen");
        MethodDefinition close = Method(panel, "Close");
        MethodDefinition drawSlider = Method(module.GetType("EZLights.LightQuickPanelUi"), "DrawSlider");
        MethodDefinition drawTarget = Method(panel, "DrawColorAndShowTarget");
        if (panel.Fields.Any(field => field.Name == "_codexRestoreTargetOnClose"))
            throw new InvalidDataException("The target restoration field already exists.");

        var restoreTarget = new FieldDefinition("_codexRestoreTargetOnClose",
            FieldAttributes.Private, module.TypeSystem.Boolean);
        panel.Fields.Add(restoreTarget);

        FieldDefinition currentLight = panel.Fields.Single(field => field.Name == "_light");
        FieldDefinition isVisible = panel.Fields.Single(field => field.Name == "_visible");
        MethodReference setDrawTarget = FindCall(requestOpen, "Studio.OCILight", "SetDrawTarget");
        MethodReference refreshNativePanel = FindCall(requestOpen, "EZLights.LightQuickPanel", "RefreshNativePanel");
        MethodDefinition gui = Method(panel, "OnGUI");
        FieldReference lightObject = gui.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>()
            .Single(f => f.Name == "objectLight");
        MethodReference equality = gui.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .First(m => m.DeclaringType.FullName == "UnityEngine.Object" && m.Name == "op_Equality");

        PreserveTargetWhenChangingLights(requestOpen, close, currentLight, isVisible, restoreTarget);
        RecordTemporaryTargetChange(requestOpen, refreshNativePanel, restoreTarget);
        RestoreTemporaryTargetOnClose(close, currentLight, restoreTarget, setDrawTarget,
            refreshNativePanel, lightObject, equality);
        PreserveExplicitTargetChoice(drawTarget, restoreTarget);
        PreserveValuesDuringSliderRepaint(drawSlider);
        ApplyChineseStrings(panel);
    }

    private static void PreserveTargetWhenChangingLights(MethodDefinition requestOpen,
        MethodDefinition close, FieldDefinition currentLight, FieldDefinition isVisible, FieldDefinition restoreTarget)
    {
        Instruction storeLight = requestOpen.Body.Instructions.Single(instruction =>
            instruction.OpCode == OpCodes.Stfld && instruction.Operand == currentLight);
        ILProcessor il = requestOpen.Body.GetILProcessor();
        Instruction originalStore = Instruction.Create(OpCodes.Nop);
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Ldfld, isVisible));
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Brfalse, originalStore));
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Call, close));
        il.InsertBefore(storeLight, originalStore);
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Ldc_I4_0));
        il.InsertBefore(storeLight, Instruction.Create(OpCodes.Stfld, restoreTarget));
    }

    private static void RecordTemporaryTargetChange(MethodDefinition requestOpen,
        MethodReference refreshNativePanel, FieldDefinition restoreTarget)
    {
        Instruction refreshCall = requestOpen.Body.Instructions.Single(instruction =>
            instruction.OpCode == OpCodes.Call && instruction.Operand == refreshNativePanel);
        ILProcessor il = requestOpen.Body.GetILProcessor();
        il.InsertBefore(refreshCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(refreshCall, Instruction.Create(OpCodes.Ldc_I4_1));
        il.InsertBefore(refreshCall, Instruction.Create(OpCodes.Stfld, restoreTarget));
    }

    private static void RestoreTemporaryTargetOnClose(MethodDefinition close,
        FieldDefinition currentLight, FieldDefinition restoreTarget, MethodReference setDrawTarget,
        MethodReference refreshNativePanel, FieldReference lightObject, MethodReference unityObjectEquality)
    {
        Instruction paletteCall = close.Body.Instructions.Single(instruction =>
            instruction.OpCode == OpCodes.Call &&
            ((MethodReference)instruction.Operand).Name == "CloseColorPalette");
        ILProcessor il = close.Body.GetILProcessor();
        Instruction skipRestore = Instruction.Create(OpCodes.Ldarg_0);
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldfld, restoreTarget));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Brfalse, skipRestore));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldfld, currentLight));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Brfalse, skipRestore));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldfld, currentLight));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldfld, lightObject));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldnull));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Call, unityObjectEquality));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Brtrue, skipRestore));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldfld, currentLight));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldc_I4_1));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldc_I4_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Callvirt, setDrawTarget));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Pop));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Call, refreshNativePanel));
        il.InsertBefore(paletteCall, skipRestore);
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Ldc_I4_0));
        il.InsertBefore(paletteCall, Instruction.Create(OpCodes.Stfld, restoreTarget));
    }

    private static void PreserveExplicitTargetChoice(MethodDefinition drawTarget,
        FieldDefinition restoreTarget)
    {
        Instruction setCall = FindCallInstruction(drawTarget, "Studio.OCILight", "SetDrawTarget");
        ILProcessor il = drawTarget.Body.GetILProcessor();
        il.InsertBefore(setCall, Instruction.Create(OpCodes.Ldarg_0));
        il.InsertBefore(setCall, Instruction.Create(OpCodes.Ldc_I4_0));
        il.InsertBefore(setCall, Instruction.Create(OpCodes.Stfld, restoreTarget));
    }

    private static void PreserveValuesDuringSliderRepaint(MethodDefinition drawSlider)
    {
        Mono.Collections.Generic.Collection<Instruction> instructions = drawSlider.Body.Instructions;
        int count = instructions.Count;
        if (count < 5 || instructions[count - 5].OpCode != OpCodes.Ldarg_2 ||
            instructions[count - 4].OpCode != OpCodes.Ldarg_3 ||
            instructions[count - 3].OpCode != OpCodes.Ldarg_S ||
            ((ParameterDefinition)instructions[count - 3].Operand).Name != "maximum" ||
            instructions[count - 2].OpCode != OpCodes.Call ||
            ((MethodReference)instructions[count - 2].Operand).Name != "Clamp" ||
            instructions[count - 1].OpCode != OpCodes.Ret)
            throw new InvalidDataException("DrawSlider no longer has the reviewed clamp-return IL.");

        ILProcessor il = drawSlider.Body.GetILProcessor();
        // Branches from mouse and repaint handlers share the ldarg.2 at count - 5.
        for (int i = count - 2; i >= count - 4; i--)
            il.Remove(instructions[i]);
    }

    private static void ApplyChineseStrings(TypeDefinition panel)
    {
        Replace(panel, "Title", "POINT LIGHT", "点光源", 1);
        Replace(panel, "Title", "SPOT LIGHT", "聚光灯", 1);
        Replace(panel, "Title", "DIRECTIONAL LIGHT", "平行光", 1);
        Replace(panel, "SliderRow", "Def", "默认", 1);
        Replace(panel, "DrawWindow", "Vertical Rot", "垂直旋转", 1);
        Replace(panel, "DrawWindow", "Horizontal Rot", "水平旋转", 1);
        Replace(panel, "DrawStrength", "Strength", "强度", 1);
        Replace(panel, "DrawRange", "Range", "范围", 1);
        Replace(panel, "DrawSpotAngle", "Spot Angle", "聚光角度", 1);
        Replace(panel, "DrawColorAndShowTarget", "Color", "颜色", 1);
        Replace(panel, "DrawColorAndShowTarget", "Show Target", "显示目标线", 2);
        Replace(panel, "DrawLayersAndShadow", "Chara", "角色", 2);
        Replace(panel, "DrawLayersAndShadow", "Map", "场景", 2);
        Replace(panel, "DrawLayersAndShadow", "Self-Shadowing", "自身阴影", 2);
    }

    private static void Replace(TypeDefinition type, string methodName, string original,
        string translated, int expectedCount)
    {
        MethodDefinition method = Method(type, methodName);
        int replaced = 0;
        foreach (Instruction instruction in method.Body.Instructions)
        {
            if (instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == original)
            {
                instruction.Operand = translated;
                replaced++;
            }
        }
        if (replaced != expectedCount)
            throw new InvalidDataException("Unexpected localization occurrence count in " +
                methodName + " for " + original + ".");
    }

    private static void VerifyCandidate(string path)
    {
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(path))
        {
            TypeDefinition panel = candidate.MainModule.GetType("EZLights.LightQuickPanel");
            if (panel == null || !panel.Fields.Any(field => field.Name == "_codexRestoreTargetOnClose"))
                throw new InvalidDataException("Candidate target restoration field is missing.");

            MethodDefinition slider = Method(candidate.MainModule.GetType("EZLights.LightQuickPanelUi"), "DrawSlider");
            Instruction[] tail = slider.Body.Instructions.Skip(slider.Body.Instructions.Count - 2).ToArray();
            if (tail[0].OpCode != OpCodes.Ldarg_2 || tail[1].OpCode != OpCodes.Ret)
                throw new InvalidDataException("Candidate slider still clamps the idle value.");

            MethodDefinition close = Method(panel, "Close");
            MethodDefinition requestOpen = Method(panel, "RequestOpen");
            MethodDefinition toggle = Method(panel, "DrawColorAndShowTarget");
            MethodDefinition layers = Method(panel, "DrawLayersAndShadow");
            MethodDefinition title = Method(panel, "Title");
            if (!HasFieldAccess(close, "_codexRestoreTargetOnClose") ||
                !HasFieldAccess(requestOpen, "_codexRestoreTargetOnClose") ||
                !HasFieldAccess(toggle, "_codexRestoreTargetOnClose") ||
                !HasCall(close, "Studio.OCILight", "SetDrawTarget") ||
                !HasCall(close, "EZLights.LightQuickPanel", "RefreshNativePanel") ||
                !HasString(toggle, "显示目标线") || !HasString(layers, "角色") ||
                !HasString(layers, "场景") || !HasString(title, "点光源"))
                throw new InvalidDataException("Candidate target restoration IL is incomplete.");
        }
    }

    private static bool HasFieldAccess(MethodDefinition method, string fieldName)
    {
        return method.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field &&
            field.Name == fieldName);
    }

    private static bool HasCall(MethodDefinition method, string typeName, string methodName)
    {
        return method.Body.Instructions.Any(instruction => instruction.Operand is MethodReference called &&
            called.DeclaringType.FullName == typeName && called.Name == methodName);
    }

    private static bool HasString(MethodDefinition method, string expected)
    {
        return method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr &&
            (string)instruction.Operand == expected);
    }

    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        if (type == null)
            throw new InvalidDataException("A required EZ Lights type is missing.");
        return type.Methods.Single(method => method.Name == name);
    }

    private static MethodReference FindCall(MethodDefinition method, string typeName, string methodName)
    {
        return (MethodReference)FindCallInstruction(method, typeName, methodName).Operand;
    }

    private static Instruction FindCallInstruction(MethodDefinition method, string typeName, string methodName)
    {
        return method.Body.Instructions.Single(instruction => instruction.Operand is MethodReference called &&
            called.DeclaringType.FullName == typeName && called.Name == methodName);
    }

    private static string Sha256(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream input = File.OpenRead(path))
        {
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }
    }
}
