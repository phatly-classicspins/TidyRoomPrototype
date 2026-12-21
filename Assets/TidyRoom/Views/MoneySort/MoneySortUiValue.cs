using System;
using System.Globalization;
using System.Linq;
namespace Game.Views
{
    public static class MoneySortUiValue
    {
        public static int Number(string value) => int.TryParse(new string((value??string.Empty).Where(char.IsDigit).ToArray()),NumberStyles.Integer,CultureInfo.InvariantCulture,out var n)?n:0;
    }
}
