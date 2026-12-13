using System.Net;

namespace smoc.Tests.Fakes;

/// <summary>
/// A configurable <see cref="HttpMessageHandler"/> fake for testing HTTP clients without network calls.
/// </summary>
public sealed class FakeHttpMessageHandler : HttpMessageHandler {
  /// <summary>
  /// Gets or sets the delegate used to handle outgoing HTTP requests.
  /// </summary>
  public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; }

  /// <summary>
  /// Initializes a new instance of the <see cref="FakeHttpMessageHandler"/> class
  /// returning <see cref="HttpStatusCode.NotFound"/> by default.
  /// </summary>
  public FakeHttpMessageHandler() {
    Handler = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
  }

  /// <summary>
  /// Initializes a new instance of the <see cref="FakeHttpMessageHandler"/> class
  /// with the specified request handler.
  /// </summary>
  /// <param name="handler">The delegate invoked for each HTTP request.</param>
  public FakeHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) {
    Handler = handler;
  }

  /// <inheritdoc/>
  protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
    return Handler(request, cancellationToken);
  }
}
