namespace Spektr.Core;

public static class AtomicFile
{
    public static async Task WriteTextAsync(string path, string text, CancellationToken cancellationToken = default)
    {
        var destination = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(destination)!;
        var temporary = Path.Combine(parent, $".spektr-{Guid.NewGuid():N}.tmp");

        try
        {
            await File.WriteAllTextAsync(temporary, text, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                // Keep the original save error if removing the temporary file also fails.
            }
            throw;
        }
    }
}
