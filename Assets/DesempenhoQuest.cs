using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Liga o Foveated Rendering fixo (FFR) do Meta Quest: a periferia de cada olho é renderizada em
/// resolução menor, onde a lente já é pouco nítida. Reduz a carga de GPU sem mexer no centro da
/// imagem, onde ficam o HUD, as placas e o teclado.
///
/// Requer o recurso "Foveated Rendering" ligado em Project Settings > XR Plug-in Management >
/// OpenXR (Android). Sem headset (Editor/PC) não há XRDisplaySubsystem ativo e nada acontece.
/// Criado sozinho ao iniciar; não usa Update (tenta por alguns segundos até o XR iniciar).
/// </summary>
public class DesempenhoQuest : MonoBehaviour
{
    [Tooltip("0 = desligado, 1 = máximo. 0,33 (baixo) preserva a nitidez perto do centro da visão.")]
    [Range(0f, 1f)] public float nivelFoveacao = 0.33f;

    private static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
    private int tentativas;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Criar()
    {
        if (FindAnyObjectByType<DesempenhoQuest>() == null)
        {
            var go = new GameObject("DesempenhoQuest");
            DontDestroyOnLoad(go);
            go.AddComponent<DesempenhoQuest>();
        }
    }

    private void Start()
    {
        InvokeRepeating(nameof(Aplicar), 0.5f, 1f);
    }

    private void Aplicar()
    {
        tentativas++;

        SubsystemManager.GetSubsystems(displays);
        foreach (XRDisplaySubsystem d in displays)
        {
            if (!d.running) continue;

            d.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None; // fixo, sem rastreio ocular
            d.foveatedRenderingLevel = nivelFoveacao;
            Debug.Log($"[DesempenhoQuest] Foveated Rendering aplicado (nível {nivelFoveacao:0.00}).");
            CancelInvoke(nameof(Aplicar));
            return;
        }

        // Sem headset ativo (Editor/PC): desiste depois de alguns segundos.
        if (tentativas >= 10) CancelInvoke(nameof(Aplicar));
    }
}
