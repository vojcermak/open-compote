using Microsoft.VisualStudio.TestPlatform.CommunicationUtilities;
using Xunit;

namespace OpenCompote.SGA.Tests;

/// <summary>
/// Tests for SgaVersionDetector class. These tests are the same for all SGA archive versions.
/// </summary>
public class SgaVersionDetectorTest
{
    public static TheoryData<byte[], SgaVersion> ValidHeaders => new()
    {
        {[.. "_ARCHIVE"u8, 0, 0, 0, 2], SgaVersion.V2}, // SGA V2
        {[.. "_ARCHIVE"u8, 0, 0, 0, 4], SgaVersion.V4}, // SGA V4 - Little endian (I32)
        {[.. "_ARCHIVE"u8, 4, 0, 0, 0], SgaVersion.V4}, // SGA V4 - Big endian (X32)
        {[.. "_ARCHIVE"u8, 0, 0, 0, 5], SgaVersion.V5}, // SGA V5 - Little endian (I32)
        {[.. "_ARCHIVE"u8, 5, 0, 0, 0], SgaVersion.V5}, // SGA V5 - Big endian (X32)
        {[.. "_ARCHIVE"u8, 0, 0, 0, 7], SgaVersion.V7}, // SGA V7 - Little endian (I32)
        {[.. "_ARCHIVE"u8, 7, 0, 0, 0], SgaVersion.V7}  // SGA V7 - Big endian (X32)
    };

    [Theory]
    [MemberData(nameof(ValidHeaders))]
    public void Detect_ReturnsCorrectValue_ForValidInput(byte[] headerBuffer, SgaVersion expectedVersion)
    {
        MemoryStream testStream = new MemoryStream(headerBuffer);
        Assert.Equal(expectedVersion, SgaVersionDetector.Detect(testStream));
    }

    [Fact]
    public void Detect_ThrowsException_ForInvalidStream()
    {
        Stream unreadableStream = new MockStream(new MemoryStream(), false);
        Stream unseekableStream = new MockStream(new MemoryStream(), true, false);

        Assert.Throws<ArgumentException>(()=>SgaVersionDetector.Detect(unreadableStream));
        Assert.Throws<ArgumentException>(()=>SgaVersionDetector.Detect(unseekableStream));
        Assert.Throws<ArgumentNullException>(()=>SgaVersionDetector.Detect(null));
    }

    public static TheoryData<byte[], Type, string> InvalidHeaders => new()
    {
        {[], typeof(EndOfStreamException), "Unable to read beyond the end of the stream."},                           // Steam is empty
        {[.."_invalid"u8], typeof(InvalidDataException), "File is not a valid SGA Archive. (invalid magic byte)"},    // Magic is invalid
        {[.."_ARCHIV"u8], typeof(EndOfStreamException), "Unable to read beyond the end of the stream."},              // Magic is too short
        {[.."_ARCHIVE"u8, 45, 20, 21, 17], typeof(InvalidDataException), "SGA version '286594093' is not supported or is invalid."} , // Version is invalid 
        {[.."_ARCHIVE"u8, 45, 20, 21], typeof(EndOfStreamException), "Unable to read beyond the end of the stream."}, // Version is too short
    };

    [Theory]
    [MemberData(nameof(InvalidHeaders))]
    public void Detect_ThrowException_ForInvalidInput(byte[] headerBuffer, Type exception, string exceptionMessage)
    {
        MemoryStream testStream = new MemoryStream(headerBuffer);
        Exception resultException = Assert.Throws(exception, () => SgaVersionDetector.Detect(testStream));
        Assert.Equal(exceptionMessage, resultException.Message);

    }
}
