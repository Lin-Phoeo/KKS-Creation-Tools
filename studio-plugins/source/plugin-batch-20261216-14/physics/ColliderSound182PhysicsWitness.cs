using UnityEngine;

public sealed class ColliderSound182PhysicsWitness : MonoBehaviour
{
    public int enters;
    public int exits;

    void OnTriggerEnter(Collider other)
    {
        enters++;
    }

    void OnTriggerExit(Collider other)
    {
        exits++;
    }
}
