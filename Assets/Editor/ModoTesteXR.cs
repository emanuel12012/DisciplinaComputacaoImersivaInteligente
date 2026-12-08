using UnityEditor;
using UnityEngine;

/// <summary>
/// Testes sem headset no Editor com o XR Device Simulator do XR Interaction Toolkit 3.5 (sample
/// "XR Device Simulator", já importado em Assets/Samples).
///
/// Liga "Instantiate Simulator Prefab" com "Instantiate In Editor Only" (mesmo que Project Settings >
/// XR Plug-in Management > XR Interaction Toolkit): o simulador só é criado no Play Mode do Editor.
/// Builds (Android/Quest e PC) não são afetados, e nada da configuração OpenXR/Android é alterado.
///
/// Isto é SIMULAÇÃO: o headset e os controles são dispositivos virtuais do Input System; não existe
/// runtime OpenXR, tracking origin real, vibração nem desempenho do Quest.
/// </summary>
public static class ModoTesteXR
{
    private const string MenuAtivar = "Ferramentas/Testes XR/Ativar XR Device Simulator (somente Editor)";
    private const string MenuDesativar = "Ferramentas/Testes XR/Desativar XR Device Simulator";
    private const string PrefabSimulador = "Assets/Samples/XR Interaction Toolkit/3.5.1/XR Device Simulator/XR Device Simulator.prefab";
    private const string AssetConfiguracao = "Assets/XRI/Settings/Resources/XRDeviceSimulatorSettings.asset";

    [MenuItem(MenuAtivar)]
    public static void Ativar()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabSimulador);
        if (prefab == null)
        {
            Debug.LogError("[Testes XR] Prefab do XR Device Simulator não encontrado em " + PrefabSimulador +
                           ". Reimporte o sample 'XR Device Simulator' do XR Interaction Toolkit no Package Manager.");
            return;
        }

        if (Definir(true, prefab))
            Debug.Log("[Testes XR] XR Device Simulator ATIVADO (somente no Play Mode do Editor). Builds não são afetados.\n" +
                      "Os atalhos de teclado e mouse aparecem no painel de ajuda do simulador, na Game View.");
    }

    [MenuItem(MenuDesativar)]
    public static void Desativar()
    {
        if (Definir(false, null))
            Debug.Log("[Testes XR] XR Device Simulator DESATIVADO.");
    }

    [MenuItem(MenuAtivar, true)]
    private static bool PodeAtivar()
    {
        var so = Configuracao();
        Menu.SetChecked(MenuAtivar, so != null && so.FindProperty("m_AutomaticallyInstantiateSimulatorPrefab").boolValue);
        return so != null;
    }

    /// <summary>True se o simulador está configurado para aparecer no Play Mode do Editor.</summary>
    public static bool Ativo()
    {
        var so = Configuracao();
        return so != null && so.FindProperty("m_AutomaticallyInstantiateSimulatorPrefab").boolValue;
    }

    private static SerializedObject Configuracao()
    {
        var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetConfiguracao);
        return asset != null ? new SerializedObject(asset) : null;
    }

    private static bool Definir(bool ligado, GameObject prefab)
    {
        var so = Configuracao();
        if (so == null)
        {
            Debug.LogError("[Testes XR] Configuração do simulador não encontrada em " + AssetConfiguracao +
                           ". Abra Project Settings > XR Plug-in Management > XR Interaction Toolkit uma vez para criá-la.");
            return false;
        }

        so.FindProperty("m_AutomaticallyInstantiateSimulatorPrefab").boolValue = ligado;
        so.FindProperty("m_AutomaticallyInstantiateInEditorOnly").boolValue = true; // nunca em builds

        if (ligado)
        {
            so.FindProperty("m_UseClassic").boolValue = true; // o sample importado é o simulador clássico
            so.FindProperty("m_SimulatorPrefab").objectReferenceValue = prefab;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(so.targetObject);
        AssetDatabase.SaveAssets();
        return true;
    }
}
