using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Detects press-and-hold on a UI element.
/// Fires OnHoldStart when the pointer goes down and OnHoldEnd when released.
/// </summary>
public class HoldButtonHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public event Action OnHoldStart;
    public event Action OnHoldEnd;

    public void OnPointerDown(PointerEventData eventData)
    {
        OnHoldStart?.Invoke();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        OnHoldEnd?.Invoke();
    }
}
