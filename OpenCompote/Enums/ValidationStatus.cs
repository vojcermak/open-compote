namespace OpenCompote.SGA;

/// <summary>
/// Used as return value of the <see cref="SgaFile.Validate"/> method. 
/// Identifies the result of the validation operation.
/// </summary>
public enum ValidationStatus
{
    /// <summary>
    /// Validation succeeded
    /// </summary>
    Valid,
    /// <summary>
    /// Validation failed
    /// </summary>
    Invalid,
    /// <summary>
    /// Validation is not configured for the file. ValidationType is set to <see cref="VerificationType.None"/>.
    /// </summary>
    NotConfigured,
    /// <summary>
    /// Validation is not supported by this file or the current configuration does not alow it.
    /// (File hash is missing, file was changed, archive Block size changed)
    /// </summary>
    NotSupported
}
