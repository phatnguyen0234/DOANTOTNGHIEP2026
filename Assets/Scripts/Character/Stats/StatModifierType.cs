// Loại phép biến đổi áp dụng cho chỉ số nhân vật.
// Thứ tự tính toán: (Base + Sum(Flat)) * (1 + Sum(PercentAdd)) * Product(1 + PercentMultiply)
public enum StatModifierType
{
    Flat = 0,
    PercentAdd = 1,
    PercentMultiply = 2
}
