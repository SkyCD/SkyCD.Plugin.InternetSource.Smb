using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Authentication;
using SkyCD.SDK.Localization;

namespace SkyCD.Plugin.InternetSource.Smb.Exceptions;

public sealed class RemoteDirectoryNotFoundException(string path) : DirectoryNotFoundException($"The remote directory was not found: {path}"), IExceptionTranslationArguments
{
    public IReadOnlyList<object> TranslationArguments => [path];
}
