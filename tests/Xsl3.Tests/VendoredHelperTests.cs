// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Text;
using Xunit;

namespace Xsl3.Tests;

public class VendoredHelperTests
{
    [Fact]
    public void GrowingBeyondTheInitialSpanPreservesText()
    {
        var builder = new ValueStringBuilder(stackalloc char[2]);
        try
        {
            builder.Append("ab");
            builder.Append('c');
            int count = builder.Capacity * 2;
            builder.Append('d', count);
            Assert.Equal("abc" + new string('d', count), builder.AsSpan().ToString());
        }
        finally
        {
            builder.Dispose();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(17)]
    public void HexConversionMatchesTheFrameworkAcrossTheStackBufferLimit(int length)
    {
        var bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)(0xA0 + i);

        string expected = Convert.ToHexString(bytes);
        Assert.Equal(expected, HexConverter.ToString(bytes));
        Assert.Equal(expected.ToLowerInvariant(), HexConverter.ToString(bytes, HexConverter.Casing.Lower));
    }
}
