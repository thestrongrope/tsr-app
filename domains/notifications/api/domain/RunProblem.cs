namespace Tsr.Notifications.Api.Domain;

/// <summary>
/// A reason a WhatsApp reminder run cannot go on that is worth showing to an admin as the run's error text (an unknown zone, WhatsApp not connected, a report that is not supplied).
/// Its message never holds a phone number, a message text or member data. Any other exception ends a run with only its type name.
/// </summary>
internal sealed class RunProblem(string message) : Exception(message);
