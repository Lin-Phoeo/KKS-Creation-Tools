using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using StudioMcp.Host;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddSingleton<BridgeClient>();
builder.Services.AddMcpServer().WithStdioServerTransport().WithToolsFromAssembly()
    .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
    {
        // The SDK binds omitted and explicit-null nullable values identically.
        var request = context.Params;
        if ((request?.Name == "character_face_set" || request?.Name == "character_gaze_set")
            && request.Arguments != null && request.Arguments.Any(pair => pair.Value.ValueKind == JsonValueKind.Null))
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = "Face/gaze controls cannot be null. Omit a field to leave it unchanged." }]
            };
        if (request?.Name == "timeline_keyframe_set" && request.Arguments != null
            && request.Arguments.TryGetValue("value", out var value) && value.ValueKind == JsonValueKind.Null)
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = "A keyframe value cannot be null. Omit value to capture the current target, or supply its typed value." }]
            };
        return await next(context, cancellationToken);
    }));
await builder.Build().RunAsync();
