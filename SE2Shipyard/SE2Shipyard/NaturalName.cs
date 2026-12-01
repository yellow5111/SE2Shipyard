using System.Collections.Generic;

namespace SE2Shipyard;

internal sealed class NaturalName : IComparer<string>
{
	public static readonly NaturalName Instance = new NaturalName();

	public int Compare(string a, string b)
	{
		if (a == null)
		{
			a = "";
		}
		if (b == null)
		{
			b = "";
		}
		int i = 0;
		int j = 0;
		while (i < a.Length && j < b.Length)
		{
			if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
			{
				int num = i;
				int num2 = j;
				for (; i < a.Length && char.IsDigit(a[i]); i++)
				{
				}
				for (; j < b.Length && char.IsDigit(b[j]); j++)
				{
				}
				string text = a.Substring(num, i - num).TrimStart('0');
				string text2 = b.Substring(num2, j - num2).TrimStart('0');
				if (text.Length != text2.Length)
				{
					return text.Length.CompareTo(text2.Length);
				}
				int num3 = string.CompareOrdinal(text, text2);
				if (num3 != 0)
				{
					return num3;
				}
			}
			else
			{
				int num4 = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
				if (num4 != 0)
				{
					return num4;
				}
				i++;
				j++;
			}
		}
		int num5 = (a.Length - i).CompareTo(b.Length - j);
		if (num5 == 0)
		{
			return string.CompareOrdinal(a, b);
		}
		return num5;
	}
}
