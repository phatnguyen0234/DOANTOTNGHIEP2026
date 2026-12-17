using System;
using UnityEngine;

[Serializable]
public class PlayerData 
{
    public Vector3 position;
    public Vector2 lastDirection;
    public float currentStamina;
    public float maxStamina;
    public int playerMoney;
    public PlayerData(Vector3 position, Vector2 lastDirection, float currentStamina, float maxStamina, int playerMoney = 0)
    {
        this.position = position;
        this.lastDirection = lastDirection;
        this.currentStamina = currentStamina;
        this.maxStamina = maxStamina;
        this.playerMoney = playerMoney;
    }
}
