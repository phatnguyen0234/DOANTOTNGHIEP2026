using System;
using UnityEngine;

[Serializable]
public class GameTimeData 
{
    public float currentHour;
    public int currentDay;
    public Season currentSeason;
    public int totalDaysElapsed;

    public GameTimeData(float currentHour, int currentDay, Season currentSeason, int totalDaysElapsed)
    {
        this.currentHour = currentHour;
        this.currentDay = currentDay;
        this.currentSeason = currentSeason;
        this.totalDaysElapsed = totalDaysElapsed;
    }
}


