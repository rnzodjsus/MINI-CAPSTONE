namespace AMRTechHub.Infrastructure;

// Domain code throws InvalidOperationException with messages written for customers/staff;
// anything else is logged server-side and replaced with a generic message so database
// internals never reach the UI.
public static class ErrorText
{
    public static string Safe(Exception ex)
    {
        if (ex is InvalidOperationException) return ex.Message;

        Console.Error.WriteLine(
            $"[{DateTime.UtcNow:O}] Unhandled {ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");
        return "Something went wrong on our side. Please try again, or contact AMR Tech Hub.";
    }
}
