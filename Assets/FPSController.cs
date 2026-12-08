using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class FPSController : MonoBehaviour
{
    [Header("Configurações de Movimento")]
    public float moveSpeed = 3.5f;
    public float mouseSensitivity = 2.0f;
    public float gravity = -9.81f;

    [Header("Configurações de Visão e Altura")]
    public float eyeHeight = 1.25f; // Altura dos olhos para corredores

    [Header("Referência da Câmera")]
    public Transform playerCamera;

    [Header("Som dos passos")]
    [Tooltip("Distância (m) percorrida entre um passo e o próximo.")]
    public float distanciaEntrePassos = 1.6f;
    private float distanciaAcumulada;

    [Header("Ponteiro (raycast estilo VR)")]
    [Tooltip("Adiciona o PlayerInteractor na câmera: laser, gatilho e teleporte em arco. Desmarque para voltar ao clique antigo.")]
    public bool usarInteractor = true;

    private CharacterController controller;
    private float rotationX = 0f;
    private float rotationY = 0f;
    private Vector3 velocity;

    // Quando true, o jogador não anda nem gira a câmera (ex.: tela de vitória).
    // O Teleportar() sempre libera, então o bloqueio acaba ao voltar ao lobby ou ao entrar num labirinto.
    public bool MovimentoBloqueado { get; private set; }

    public void BloquearMovimento(bool bloquear)
    {
        MovimentoBloqueado = bloquear;
    }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    void Start()
    {
        if (controller != null)
        {
            controller.height = 1.4f;
            controller.center = new Vector3(0, 0.7f, 0); // Pivô exatamente nos pés
            controller.radius = 0.3f;
            controller.stepOffset = 0.1f;
        }

        if (playerCamera == null)
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam != null) playerCamera = cam.transform;
        }

        if (playerCamera != null)
        {
            playerCamera.localPosition = new Vector3(0, eyeHeight, 0);
        }

        if (usarInteractor && playerCamera != null && playerCamera.GetComponent<PlayerInteractor>() == null)
            playerCamera.gameObject.AddComponent<PlayerInteractor>();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // MÉTODO SEGURO DE TELETRANSPORTE
    // 'travarCursor = true' bloqueia o rato para o labirinto.
    // 'travarCursor = false' liberta o rato ao voltar ao Lobby.
    public void Teleportar(Vector3 novaPosicao, float yawRotation = 0f, bool travarCursor = true)
    {
        if (controller == null) controller = GetComponent<CharacterController>();

        // 1. Desativa a física para evitar conflitos de colisão durante o transporte
        // Qualquer teleporte (voltar ao lobby, entrar no labirinto) devolve o controle ao jogador.
        MovimentoBloqueado = false;

        controller.enabled = false;

        // 2. Define a nova posição e zera a velocidade de queda acumulada
        transform.position = novaPosicao;
        velocity = Vector3.zero;

        // 3. Reseta e alinha a rotação da câmara/jogador (olhar reto no horizonte)
        rotationY = yawRotation;
        rotationX = 0f;

        transform.rotation = Quaternion.Euler(0f, rotationY, 0f);

        if (playerCamera != null)
        {
            playerCamera.localRotation = Quaternion.identity;
            playerCamera.localPosition = new Vector3(0, eyeHeight, 0);
        }

        // 4. Força a sincronização instantânea das transformações na física do Unity
        Physics.SyncTransforms();
        controller.enabled = true;

        // 5. Configura o estado do cursor
        if (travarCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void AtualizarPassos(Vector3 movimento)
    {
        Vector3 horizontal = new Vector3(movimento.x, 0f, movimento.z);
        bool andando = controller.isGrounded && horizontal.sqrMagnitude > 0.25f;

        if (!andando)
        {
            // Parado ou no ar: ao recomeçar, o primeiro passo sai logo.
            distanciaAcumulada = distanciaEntrePassos * 0.6f;
            return;
        }

        distanciaAcumulada += horizontal.magnitude * Time.deltaTime;

        if (distanciaAcumulada >= distanciaEntrePassos)
        {
            distanciaAcumulada = 0f;
            GerenciadorSom.Tocar(TipoSom.Passo);
        }
    }

    void Update()
    {
        // 1. Rotação com o Rato (Apenas ativa se o cursor estiver bloqueado)
        if (Cursor.lockState == CursorLockMode.Locked && !MovimentoBloqueado)
        {
            float mouseX = EntradaCompat.Eixo("Mouse X") * mouseSensitivity;
            float mouseY = EntradaCompat.Eixo("Mouse Y") * mouseSensitivity;

            rotationY += mouseX;
            rotationX -= mouseY;
            rotationX = Mathf.Clamp(rotationX, -80f, 80f);

            transform.rotation = Quaternion.Euler(0f, rotationY, 0f);

            if (playerCamera != null)
            {
                playerCamera.localRotation = Quaternion.Euler(rotationX, 0f, 0f);
            }
        }

        if (playerCamera != null)
        {
            playerCamera.localPosition = new Vector3(0, eyeHeight, 0);
        }

        // 2. Movimentação Física (WASD)
        float moveX = EntradaCompat.Eixo("Horizontal");
        float moveZ = EntradaCompat.Eixo("Vertical");

        Vector3 moveInput = MovimentoBloqueado
            ? Vector3.zero
            : (transform.right * moveX + transform.forward * moveZ).normalized;

        if (controller != null && controller.enabled)
        {
            if (controller.isGrounded && velocity.y < 0)
            {
                velocity.y = -2f;
            }

            velocity.y += gravity * Time.deltaTime;

            Vector3 finalMove = (moveInput * moveSpeed) + new Vector3(0, velocity.y, 0);
            controller.Move(finalMove * Time.deltaTime);

            AtualizarPassos(finalMove);
        }

        // 3. Soltar Cursor (ESC)
        if (EntradaCompat.TeclaPressionada(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}