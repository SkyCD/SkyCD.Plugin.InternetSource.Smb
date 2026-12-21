using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Authentication;
using SkyCD.SDK.Localization;

namespace SkyCD.Plugin.InternetSource.Smb.Exceptions;

public sealed class RemotePortNotSupportedException(string scheme, int requestedPort, int defaultPort) : NotSupportedException($"The {scheme.ToUpperInvariant()} scanner cannot use port {requestedPort}. It supports the default port {defaultPort}."), IExceptionTranslationArguments
{
    public IReadOnlyList<object> TranslationArguments => [scheme.ToUpperInvariant(), requestedPort, defaultPort];
}
