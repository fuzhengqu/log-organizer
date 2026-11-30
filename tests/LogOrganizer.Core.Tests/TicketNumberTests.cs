using LogOrganizer.Core;

namespace LogOrganizer.Core.Tests;

[TestClass]
public sealed class TicketNumberTests
{
    [TestMethod]
    [DataRow("0")]
    [DataRow("123456")]
    public void TryParse_AcceptsAsciiDigits(string input)
    {
        Assert.IsTrue(TicketNumber.TryParse(input, out var ticketNumber));
        Assert.AreEqual(input, ticketNumber);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("12a")]
    [DataRow("12-3")]
    [DataRow("１２３")]
    [DataRow("١٢٣")]
    public void TryParse_RejectsEmptyOrNonAsciiDigits(string? input)
    {
        Assert.IsFalse(TicketNumber.TryParse(input, out _));
    }

    [TestMethod]
    [DataRow("123456")]
    [DataRow("123456\r\n")]
    [DataRow("123456\n")]
    [DataRow(" 123456")]
    [DataRow("123456 ")]
    [DataRow("\t123456\r\n")]
    [DataRow("123456\u00A0")]
    [DataRow("123456\u200B")]
    [DataRow("12\u200D3456")]
    [DataRow("1 2 3 4 5 6")]
    public void CleanPasted_DropsWhitespaceAndInvisibleCharacters(string input)
    {
        var cleaning = TicketNumber.CleanPasted(input);

        Assert.IsTrue(cleaning.Accepted, input);
        Assert.AreEqual("123456", cleaning.Digits);
    }

    [TestMethod]
    public void CleanPasted_ReportsEmptyWhenNothingUsableRemains()
    {
        foreach (var input in new string?[] { null, "", "   ", "\r\n", "\u200B" })
        {
            var cleaning = TicketNumber.CleanPasted(input);
            Assert.AreEqual(TicketNumber.PasteResult.Empty, cleaning.Result, input);
        }
    }

    [TestMethod]
    [DataRow("12a")]
    [DataRow("12-3")]
    [DataRow("１２３")]
    [DataRow("١٢٣")]
    [DataRow("123.456")]
    public void CleanPasted_RefusesRealNonDigits(string input)
    {
        var cleaning = TicketNumber.CleanPasted(input);

        Assert.AreEqual(TicketNumber.PasteResult.ContainsNonDigit, cleaning.Result, input);
    }

    [TestMethod]
    public void CleanPasted_RefusesResultLongerThanLimit()
    {
        var atLimit = new string('7', TicketNumber.MaxLength);
        Assert.IsTrue(TicketNumber.CleanPasted(atLimit).Accepted);

        var overLimit = new string('7', TicketNumber.MaxLength + 1);
        Assert.AreEqual(TicketNumber.PasteResult.TooLong, TicketNumber.CleanPasted(overLimit).Result);

        // A trailing line break must not count towards the limit.
        Assert.IsTrue(TicketNumber.CleanPasted(atLimit + "\r\n").Accepted);
    }

    [TestMethod]
    public void MergePaste_InsertsAtCaret()
    {
        Assert.AreEqual("123456", TicketNumber.MergePaste(string.Empty, 0, 0, "123456"));
        Assert.AreEqual("12003456", TicketNumber.MergePaste("123456", 2, 0, "00"));
    }

    [TestMethod]
    public void MergePaste_ReplacesSelection()
    {
        // "123456", select "3456", paste "99" -> "1299"
        Assert.AreEqual("1299", TicketNumber.MergePaste("123456", 2, 4, "99"));
        // Select all, then paste replaces everything.
        Assert.AreEqual("77", TicketNumber.MergePaste("123456", 0, 6, "77"));
    }

    [TestMethod]
    public void MergePaste_ReturnsNullWhenResultExceedsLimit()
    {
        var atLimit = new string('7', TicketNumber.MaxLength);
        // Insert without replacing would push past the limit and is refused.
        Assert.IsNull(TicketNumber.MergePaste(atLimit, atLimit.Length, 0, "0"));
        // Replacing one selected character keeps the same length and is allowed.
        Assert.AreEqual(new string('7', TicketNumber.MaxLength - 1) + "0",
            TicketNumber.MergePaste(atLimit, atLimit.Length - 1, 1, "0"));

        // Replacing the whole selection stays within the limit.
        Assert.AreEqual(atLimit, TicketNumber.MergePaste(atLimit, 0, atLimit.Length, atLimit));
    }

    [TestMethod]
    public void MergePaste_ToleratesOutOfRangeSelection()
    {
        Assert.AreEqual("12", TicketNumber.MergePaste("1", 99, 99, "2"));
    }
}
