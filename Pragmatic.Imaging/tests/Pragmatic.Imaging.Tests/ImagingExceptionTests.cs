using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Tests;

public class ImagingExceptionTests
{
    [Fact]
    public void Constructor_WithMessage_SetsMessageAndReason()
    {
        var ex = new ImagingException("decode failed", ImagingError.DecodeFailed);

        ex.Message.Should().Be("decode failed");
        ex.Reason.Should().Be(ImagingError.DecodeFailed);
        ex.InnerException.Should().BeNull();
    }

    [Fact]
    public void Constructor_WithMessageAndInner_PreservesInnerAndReason()
    {
        var inner = new InvalidOperationException("root cause");

        var ex = new ImagingException("wrapper", inner, ImagingError.EncodeFailed);

        ex.Message.Should().Be("wrapper");
        ex.Reason.Should().Be(ImagingError.EncodeFailed);
        ex.InnerException.Should().BeSameAs(inner);
    }

    [Fact]
    public void Type_IsException()
    {
        new ImagingException("x", ImagingError.DecodeFailed).Should().BeAssignableTo<Exception>();
    }
}
