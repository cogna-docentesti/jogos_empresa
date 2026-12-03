// Assets/Editor/Simulation/PolicyAdminImporter.cs
// Menus do Editor para trazer as políticas cadastradas pelo pessoal de ADM para o jogo.
//
//   Portal admin ou planilha  ->  admin-data/policies.json  ->  Tools > Jogo > Políticas > Importar do Admin
//                                                           ->  Assets/Resources/Simulation/SimulationConfig.asset
//
// A planilha (.xlsx) é convertida em JSON pelo portal (botão "Importar planilha").
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class PolicyAdminImporter
{
    private const string ConfigPath = "Assets/Resources/Simulation/SimulationConfig.asset";

    public static string JsonPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "admin-data", "policies.json");

    [MenuItem("Tools/Jogo/Políticas/Importar do Admin (admin-data/policies.json)")]
    public static void ImportFromMenu()
    {
        var config = AssetDatabase.LoadAssetAtPath<SimulationConfigAsset>(ConfigPath);
        if (config == null) { EditorUtility.DisplayDialog("Políticas", "SimulationConfig.asset não encontrado em " + ConfigPath, "OK"); return; }
        if (!File.Exists(JsonPath)) { EditorUtility.DisplayDialog("Políticas", "Arquivo não encontrado:\n" + JsonPath, "OK"); return; }

        var doc = JsonUtility.FromJson<PolicyAdminDocument>(File.ReadAllText(JsonPath));
        var errors = PolicyAdminSync.Validate(doc);
        if (errors.Count > 0)
        {
            EditorUtility.DisplayDialog("Políticas: nada foi importado", string.Join("\n", errors), "OK");
            return;
        }

        // Simula numa cópia para mostrar o que vai mudar antes de gravar.
        var log = PolicyAdminSync.Apply(PolicyAdminSync.Copy(config.policies), doc);
        if (log.Count == 0) { EditorUtility.DisplayDialog("Políticas", "O asset já está igual ao admin.", "OK"); return; }
        if (!EditorUtility.DisplayDialog("Importar políticas do admin?", string.Join("\n", log), "Importar", "Cancelar")) return;

        Undo.RecordObject(config, "Importar políticas do admin");
        PolicyAdminSync.Apply(config.policies, doc);
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssets();
        Debug.Log("[Políticas] Importadas do admin:\n" + string.Join("\n", log));
    }

    [MenuItem("Tools/Jogo/Políticas/Exportar para o Admin (admin-data/policies.json)")]
    public static void ExportFromMenu()
    {
        var config = AssetDatabase.LoadAssetAtPath<SimulationConfigAsset>(ConfigPath);
        if (config == null) return;
        if (File.Exists(JsonPath) && !EditorUtility.DisplayDialog("Exportar políticas",
                "Substituir admin-data/policies.json pelas políticas do SimulationConfig.asset?", "Substituir", "Cancelar")) return;
        var doc = PolicyAdminSync.FromConfig(config.policies, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
        Directory.CreateDirectory(Path.GetDirectoryName(JsonPath));
        File.WriteAllText(JsonPath, JsonUtility.ToJson(doc, true) + "\n");
        Debug.Log("[Políticas] Exportadas para " + JsonPath);
    }
}
