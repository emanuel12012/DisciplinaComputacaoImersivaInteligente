using UnityEngine;

public class GoalTrigger : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.GetComponent<FPSController>() != null)
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.FinalizarPartida();
            }
        }
    }
}