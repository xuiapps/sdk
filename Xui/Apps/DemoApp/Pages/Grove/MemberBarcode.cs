namespace Xui.Apps.DemoApp.Pages.Grove;

// EAN-13, using a restricted circulation prefix for the fictional store.
internal static class MemberBarcode
{
    private static readonly string[] Left =
    [
        "0001101", "0011001", "0010011", "0111101", "0100011",
        "0110001", "0101111", "0111011", "0110111", "0001011"
    ];
    private static readonly string[] Parity =
    [
        "LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG",
        "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"
    ];

    internal static string Complete(string digits)
    {
        if (digits.Length != 12 || !digits.All(char.IsAsciiDigit))
            throw new ArgumentException("Expected 12 decimal digits.", nameof(digits));
        int sum = 0;
        for (int i = 0; i < digits.Length; i++)
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return digits + (char)('0' + (10 - sum % 10) % 10);
    }

    internal static string Encode(string number)
    {
        var bits = new System.Text.StringBuilder("101", 95);
        for (int i = 1; i <= 12; i++)
        {
            if (i == 7) bits.Append("01010");
            var pattern = Left[number[i] - '0'];
            bool reverse = i <= 6 && Parity[number[0] - '0'][i-1] == 'G';
            for (int j = 0; j < 7; j++)
            {
                bool bar = pattern[reverse ? 6-j : j] == '1';
                bits.Append(bar ^ (reverse || i > 6) ? '1' : '0');
            }
        }
        return bits.Append("101").ToString();
    }
}
