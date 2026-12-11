using System;

// Giao diện chỉ đọc cho mọi hệ thống gameplay và UI truy vấn chỉ số nhân vật.
public interface IReadOnlyStats
{
    StatDatabase Database { get; }

    float GetValue(StatType statType);
    float GetBaseValue(StatType statType);
    StatBreakdown GetStatBreakdown(StatType statType);

    // (statType, oldValue, newValue) - Chỉ phát khi giá trị thực sự thay đổi.
    event Action<StatType, float, float> OnStatChanged;

    // Phát một lần duy nhất sau khi toàn bộ chỉ số trong một đợt cập nhật đã được tính lại nhất quán.
    event Action OnStatsBatchChanged;
}
