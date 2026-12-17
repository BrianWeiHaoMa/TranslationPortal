using System.Text.Json.Nodes;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Message-exchange helpers for operated headless Edge page checks (<see cref="PointerSession"/> against
/// <see cref="AppRig"/>): incremental host-message delivery, intent answering, and transcript entry acknowledgment.
/// </summary>
internal static class OperatedPageSession
{
    public static void DeliverNew(AppRig app, PointerSession page, ref int cursor)
    {
        var messages = app.Sent;
        for (; cursor < messages.Count; cursor++)
        {
            page.Deliver(messages[cursor]);
        }
    }

    public static void AnswerLatestIntents(AppRig app, PointerSession page, ref int intentCursor, ref int sentCursor)
    {
        var intents = page.Intents();
        for (; intentCursor < intents.Length; intentCursor++)
        {
            app.PageSays(intents[intentCursor]);
        }

        DeliverNew(app, page, ref sentCursor);
    }

    public static void ClickSelector(PointerSession page, string selector)
    {
        var middle = page.Evaluate<double[]>($$"""
            (() => {
              const element = document.querySelector("{{selector}}");
              element.scrollIntoView({ block: 'nearest' });
              const box = element.getBoundingClientRect();
              return [box.left + box.width / 2, box.top + box.height / 2];
            })()
            """);
        page.Move(middle[0], middle[1]);
        page.Press(middle[0], middle[1]);
        page.Release(middle[0], middle[1]);
    }

    public static void AcknowledgeEntry(AppRig app, PointerSession page, int number, ref int sentCursor)
    {
        DeliverNew(app, page, ref sentCursor);
        var ack = page.Evaluate<string[]>("window.standInPosted")
            .Last(message =>
            {
                var node = JsonNode.Parse(message)!;
                return (string?)node["type"] == WindowMessages.AcknowledgedType && (int?)node["number"] == number;
            });
        app.PageSays(ack);
        app.Advance(TimeSpan.FromMilliseconds(500));
        DeliverNew(app, page, ref sentCursor);
    }
}
