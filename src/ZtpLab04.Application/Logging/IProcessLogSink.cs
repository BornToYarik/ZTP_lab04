using ZtpLab04.Application.Dtos;

namespace ZtpLab04.Application.Logging;

/// <summary>
/// Abstraction for recording and querying application process logs in English.
/// </summary>
public interface IProcessLogSink
{
    void Record(string level, string category, string message);

    IReadOnlyList<ProcessLogEntryDto> GetEntries(int maxEntries = 200);
}
