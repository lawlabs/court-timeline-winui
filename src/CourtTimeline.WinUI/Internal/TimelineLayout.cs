namespace CourtTimeline;

// Pure calendar/layout logic, shared with the cross-platform tests.
internal static class TimelineLayout
{
    internal const double LabelWidth = 166;
    internal const double EventWidth = 138;
    internal const double EventGap = 8;
    internal const int MaxEventLanes = 3;

    internal sealed record EventPlacement(CourtEvent Event, double Point, double Left, int Lane);
    internal enum StageEdge { None, Open, Deadline, Expired }

    internal sealed record Row(CourtStage? Stage, double Top, double Height, double Left,
        double Width, double LeadWidth, double FactWidth, StageEdge Edge, DateOnly VisualStart, DateOnly VisualEnd,
        IReadOnlyList<EventPlacement> Events, IReadOnlyList<CourtEvent> OverflowEvents);
    internal sealed record LinkPlacement(CourtTimelineLink Link, CourtStage Stage, double EventX, double EventY, double StageX, double StageY, double Bend = 0);
    internal sealed record Result(double Width, double Height, double DayWidth, IReadOnlyList<Row> Rows, IReadOnlyList<LinkPlacement> Links)
    {
        internal double X(DateOnly date, DateOnly start) => LabelWidth + (date.DayNumber - start.DayNumber) * DayWidth;
        internal bool Contains(CourtTimelineSelection selection) => selection.Kind switch
        {
            CourtTimelineItemKind.Stage => Rows.Any(row => row.Stage?.Id == selection.Id && row.Width > 0),
            CourtTimelineItemKind.Event => Rows.Any(row => row.Events.Any(e => e.Event.Id == selection.Id)
                || row.OverflowEvents.Any(e => e.Id == selection.Id)),
            _ => false
        };
    }

    internal static void Validate(CourtTimelineData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.End <= data.Start) throw new ArgumentException("End must be after Start (exclusive axis boundary).", nameof(data));
        ArgumentNullException.ThrowIfNull(data.Stages);
        ArgumentNullException.ThrowIfNull(data.Events);
        var stages = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stage in data.Stages)
        {
            if (stage is null || string.IsNullOrWhiteSpace(stage.Id) || !stages.Add(stage.Id))
                throw new ArgumentException("Stages must have nonempty, unique IDs.", nameof(data));
            if (stage.PossibleFrom is { } possible && possible >= stage.Start)
                throw new ArgumentException($"Stage '{stage.Id}' becomes possible on or after it starts.", nameof(data));
            if (stage.Closed is { } closed && closed < stage.Start)
                throw new ArgumentException($"Stage '{stage.Id}' closes before it starts.", nameof(data));
            if (stage.Deadline is { } deadline && deadline < stage.Start)
                throw new ArgumentException($"Stage '{stage.Id}' deadline is before it starts.", nameof(data));
            if (!Enum.IsDefined(stage.State) || !Enum.IsDefined(stage.Tone))
                throw new ArgumentException($"Stage '{stage.Id}' has an unknown state or tone.", nameof(data));
        }
        var events = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in data.Events)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id) || !events.Add(item.Id))
                throw new ArgumentException("Events must have nonempty, unique IDs.", nameof(data));
            if (item.StageId is not null && !stages.Contains(item.StageId)) throw new ArgumentException($"Event '{item.Id}' references an unknown stage.", nameof(data));
        }
        foreach (var link in data.Links)
        {
            if (link is null || !Enum.IsDefined(link.Kind) || !events.Contains(link.EventId) || !stages.Contains(link.StageId))
                throw new ArgumentException("A timeline link must refer to an existing event and stage.", nameof(data));
        }
    }

    internal static Result Calculate(CourtTimelineData data, DateOnly today, double viewportWidth, double zoom,
        CourtTimelineDetail detail = CourtTimelineDetail.All, string? appealStageId = null)
    {
        Validate(data);
        if (!double.IsFinite(viewportWidth) || viewportWidth <= 0) throw new ArgumentOutOfRangeException(nameof(viewportWidth));
        if (!double.IsFinite(zoom) || zoom is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(zoom));
        // At normal desktop widths Fit occupies exactly the viewport. Very narrow hosts scroll.
        double width = Math.Max(480, viewportWidth) * zoom;
        double dayWidth = (width - LabelWidth - 24) / (data.End.DayNumber - data.Start.DayNumber);
        double X(int day) => LabelWidth + (day - data.Start.DayNumber) * dayWidth;
        int Clip(int day) => Math.Clamp(day, data.Start.DayNumber, data.End.DayNumber);
        var rows = new List<Row>();
        double top = 76;
        var linksToDraw = appealStageId is not null
            ? data.Links.Where(l => l.Kind == CourtTimelineLinkKind.Appeal && l.StageId == appealStageId).ToArray()
            : detail == CourtTimelineDetail.Stages ? [] : data.Links;
        HashSet<string>? visibleIds = appealStageId is not null
            ? linksToDraw.Select(l => l.EventId).ToHashSet()
            : detail switch
            {
                CourtTimelineDetail.Stages => [],
                CourtTimelineDetail.Key => data.Events.Where(e => e.IsStageBoundary).Select(e => e.Id)
                    .Concat(linksToDraw.Where(l => l.Kind is CourtTimelineLinkKind.Appeal or CourtTimelineLinkKind.ReviewWindow).Select(l => l.EventId)).ToHashSet(),
                _ => null,
            };
        var eventsByStage = data.Events.ToLookup(item => item.StageId, StringComparer.Ordinal);
        int tomorrow = today.DayNumber + 1;
        foreach (var stage in data.Stages)
        {
            int factStart = stage.Start.DayNumber;
            int bandStart = stage.PossibleFrom is { } possible ? possible.DayNumber : factStart;
            bool closed = stage.State != CourtStageState.Potential && (stage.State == CourtStageState.Completed || stage.Closed is not null);
            int InclusiveEnd(DateOnly? day, int fallback) => (day?.DayNumber ?? fallback) + 1;
            int bandEnd;
            var edge = StageEdge.None;
            if (stage.State == CourtStageState.Potential)
                bandEnd = InclusiveEnd(stage.Deadline, factStart);
            else if (closed)
                bandEnd = InclusiveEnd(stage.Closed ?? stage.Deadline, factStart);
            else if (stage.Deadline is { } promise && promise.DayNumber > today.DayNumber)
            {
                bandEnd = promise.DayNumber + 1;
                edge = StageEdge.Deadline;
            }
            else if (stage.Deadline is not null)
            {
                bandEnd = tomorrow;
                edge = StageEdge.Expired;
            }
            else
            {
                bandEnd = tomorrow;
                edge = StageEdge.Open;
            }
            if (!closed)
            {
                foreach (var item in eventsByStage[stage.Id])
                {
                    if (item.Date < data.Start || item.Date >= data.End) continue;
                    bandEnd = Math.Max(bandEnd, item.Date.DayNumber + 1);
                }
            }
            // Fact includes the whole of today. Only a future deadline, or a later linked event, continues as hatch.
            int factEnd = stage.State == CourtStageState.Potential
                ? factStart
                : closed ? bandEnd : Math.Min(bandEnd, Math.Max(factStart, tomorrow));
            if (bandEnd < bandStart) bandStart = bandEnd;
            if (bandEnd > data.End.DayNumber || bandEnd <= bandStart) edge = StageEdge.None;
            int drawStart = Clip(bandStart);
            int drawEnd = Clip(bandEnd);
            double left = X(drawStart);
            var (placements, overflow, height) = PlaceEvents(eventsByStage[stage.Id]);
            bool hasBand = drawEnd > drawStart;
            if (!hasBand && placements.Count == 0 && overflow.Count == 0) continue;
            int leadDay = Math.Clamp(factStart, drawStart, drawEnd);
            int factDay = Math.Clamp(factEnd, drawStart, drawEnd);
            double lead = X(leadDay) - left;
            double fact = Math.Max(0, X(factDay) - X(Math.Max(drawStart, factStart)));
            var visualStart = DateOnly.FromDayNumber(hasBand ? drawStart : stage.Start.DayNumber);
            var visualEnd = DateOnly.FromDayNumber(hasBand ? drawEnd - 1 : stage.Start.DayNumber);
            rows.Add(new(stage, top, height, left, hasBand ? X(drawEnd) - left : 0, lead, fact, hasBand ? edge : StageEdge.None,
                visualStart, visualEnd, placements, overflow));
            top += height;
        }
        var (unassigned, unassignedOverflow, unassignedHeight) = PlaceEvents(eventsByStage[null]);
        if (unassigned.Count > 0 || unassignedOverflow.Count > 0)
        {
            rows.Add(new(null, top, unassignedHeight, LabelWidth, 0, 0, 0, StageEdge.None,
                data.Start, data.Start, unassigned, unassignedOverflow));
            top += unassignedHeight;
        }
        var contentHeight = Math.Max(200, top);
        if (linksToDraw.Count == 0) return new(width, contentHeight, dayWidth, rows, []);

        var visibleStages = rows.Where(row => row.Stage is not null && row.Width > 0).ToDictionary(row => row.Stage!.Id);
        var visibleEvents = rows.SelectMany(row => row.Events.Select(e => (e.Event, row.Top))
            .Concat(row.OverflowEvents.Select(e => (Event: e, row.Top)))).ToDictionary(pair => pair.Event.Id);
        var links = new List<LinkPlacement>();
        foreach (var link in linksToDraw.Distinct())
        {
            if (!visibleStages.TryGetValue(link.StageId, out var row) || !visibleEvents.TryGetValue(link.EventId, out var point))
                continue;
            var stage = row.Stage!;
            if (stage.Start < data.Start || stage.Start >= data.End) continue;
            if ((stage.State == CourtStageState.Potential) != (link.Kind == CourtTimelineLinkKind.ReviewWindow)) continue;
            var eventY = point.Top + 64;
            links.Add(new(link, stage, X(point.Event.Date.DayNumber) + dayWidth / 2, eventY,
                X(stage.Start.DayNumber), eventY < row.Top ? row.Top : row.Top + 52));
        }
        var coincident = links.Select((p, i) => (p, i)).GroupBy(pair => (pair.p.EventX, pair.p.EventY, pair.p.StageX, pair.p.StageY));
        foreach (var group in coincident.Where(group => group.Count() > 1))
        {
            int ordinal = 0;
            double center = (group.Count() - 1) / 2d;
            foreach (var (placement, index) in group)
                links[index] = placement with { Bend = (ordinal++ - center) * 24 };
        }
        return new(width, contentHeight, dayWidth, rows, links);

        (List<EventPlacement> Placements, List<CourtEvent> Overflow, double Height) PlaceEvents(IEnumerable<CourtEvent> items)
        {
            var laneEnds = new List<double>();
            var placements = new List<EventPlacement>();
            var overflow = new List<CourtEvent>();
            foreach (var item in items
                .Where(e => e.Date >= data.Start && e.Date < data.End && (visibleIds is null || visibleIds.Contains(e.Id)))
                .OrderBy(e => e.Date).ThenBy(e => e.Id, StringComparer.Ordinal))
            {
                double point = X(item.Date.DayNumber) + dayWidth / 2;
                double labelLeft = Math.Clamp(point - 12, LabelWidth, width - EventWidth - 8);
                int lane = laneEnds.FindIndex(laneEnd => laneEnd + EventGap <= labelLeft);
                if (lane < 0)
                {
                    if (laneEnds.Count == MaxEventLanes) { overflow.Add(item); continue; }
                    lane = laneEnds.Count;
                    laneEnds.Add(0);
                }
                laneEnds[lane] = labelLeft + EventWidth;
                placements.Add(new(item, point, labelLeft, lane));
            }
            double height = visibleIds is not null && placements.Count == 0 ? 84 : Math.Max(164, 88 + (laneEnds.Count + (overflow.Count > 0 ? 1 : 0)) * 44);
            return (placements, overflow, height);
        }
    }
}
