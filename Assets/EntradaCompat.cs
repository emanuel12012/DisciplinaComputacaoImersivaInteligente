using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Leitura de mouse e teclado que funciona com qualquer "Active Input Handling":
///   - Input Manager (antigo) ou Both: usa a classe Input de sempre.
///   - Input System Package (New): usa Mouse.current e Keyboard.current.
///
/// Com o Input System novo ativo, qualquer chamada à classe UnityEngine.Input lança
/// InvalidOperationException em tempo de execução (não é erro de compilação). Por isso os scripts
/// do jogo leem a entrada por aqui.
/// </summary>
public static class EntradaCompat
{
    public static bool MouseBotaoPressionado(int botao)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(botao);
#elif ENABLE_INPUT_SYSTEM
        Mouse m = Mouse.current;
        if (m == null) return false;

        switch (botao)
        {
            case 0: return m.leftButton.wasPressedThisFrame;
            case 1: return m.rightButton.wasPressedThisFrame;
            case 2: return m.middleButton.wasPressedThisFrame;
            default: return false;
        }
#else
        return false;
#endif
    }

    public static bool MouseBotaoSegurado(int botao)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButton(botao);
#elif ENABLE_INPUT_SYSTEM
        Mouse m = Mouse.current;
        if (m == null) return false;

        switch (botao)
        {
            case 0: return m.leftButton.isPressed;
            case 1: return m.rightButton.isPressed;
            case 2: return m.middleButton.isPressed;
            default: return false;
        }
#else
        return false;
#endif
    }

    public static Vector3 PosicaoMouse()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.mousePosition;
#elif ENABLE_INPUT_SYSTEM
        Mouse m = Mouse.current;
        if (m == null) return Vector3.zero;

        Vector2 p = m.position.ReadValue();
        return new Vector3(p.x, p.y, 0f);
#else
        return Vector3.zero;
#endif
    }

    public static bool TeclaPressionada(KeyCode tecla)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(tecla);
#elif ENABLE_INPUT_SYSTEM
        Key k;
        Keyboard kb = Keyboard.current;
        if (kb == null || !ConverterTecla(tecla, out k)) return false;

        return kb[k].wasPressedThisFrame;
#else
        return false;
#endif
    }

    public static bool TeclaSegurada(KeyCode tecla)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(tecla);
#elif ENABLE_INPUT_SYSTEM
        Key k;
        Keyboard kb = Keyboard.current;
        if (kb == null || !ConverterTecla(tecla, out k)) return false;

        return kb[k].isPressed;
#else
        return false;
#endif
    }

    /// <summary>
    /// Eixos usados pelo FPSController: "Mouse X", "Mouse Y", "Horizontal" e "Vertical".
    /// No Input System novo os eixos do mouse são aproximados (delta em pixels x 0,05).
    /// </summary>
    public static float Eixo(string nome)
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetAxis(nome);
#elif ENABLE_INPUT_SYSTEM
        Mouse m = Mouse.current;
        Keyboard kb = Keyboard.current;

        switch (nome)
        {
            case "Mouse X":
                return m != null ? m.delta.ReadValue().x * 0.05f : 0f;

            case "Mouse Y":
                return m != null ? m.delta.ReadValue().y * 0.05f : 0f;

            case "Horizontal":
                if (kb == null) return 0f;
                return (kb[Key.D].isPressed || kb[Key.RightArrow].isPressed ? 1f : 0f)
                     - (kb[Key.A].isPressed || kb[Key.LeftArrow].isPressed ? 1f : 0f);

            case "Vertical":
                if (kb == null) return 0f;
                return (kb[Key.W].isPressed || kb[Key.UpArrow].isPressed ? 1f : 0f)
                     - (kb[Key.S].isPressed || kb[Key.DownArrow].isPressed ? 1f : 0f);

            default:
                return 0f;
        }
#else
        return 0f;
#endif
    }

#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
    // KeyCode e Key têm nomes iguais para letras, Escape, Space etc. (ex.: KeyCode.E -> Key.E).
    private static bool ConverterTecla(KeyCode tecla, out Key key)
    {
        return System.Enum.TryParse(tecla.ToString(), out key);
    }
#endif
}