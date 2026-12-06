using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace CourtTimeline;

public sealed partial class CourtTimelineView
{
    private readonly List<(Button Button, CourtTimelineSelection Selection, CourtStage? Stage, Rectangle? Outline, TextBlock? Title)> _selectionVisuals = [];
    private readonly List<(Button Button, TimelineLayout.Row Row)> _overflowButtons = [];
    private TextBlock? _todayLabel;

    private readonly Dictionary<string, Brush> _brushes = new(StringComparer.Ordinal);
    private Brush Brush(string name)
    {
        if (!_brushes.TryGetValue(name, out var brush))
            _brushes[name] = brush = TimelineTheme.Get(this, name, _highContrast);
        return brush;
    }
    private Brush Tone(CourtStage? stage, bool faint = false)
    {
        if (stage is null) return Brush("Brand");
        var key = $"Tone:{stage.Tone}:{faint}";
        if (!_brushes.TryGetValue(key, out var brush))
            _brushes[key] = brush = TimelineTheme.Tone(this, stage.Tone, _highContrast, faint);
        return brush;
    }
    private string Day(DateOnly date) => date.ToString("d MMM", Culture).TrimEnd('.');
    private TextBlock Text(string value, double size, string brush = "Text", bool bold = false) => new()
    {
        Text = value, FontSize = size, Foreground = Brush(brush), Language = Culture.IetfLanguageTag,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis
    };
    private void Put(FrameworkElement element, double x, double y)
    {
        Canvas.SetLeft(element, x); Canvas.SetTop(element, y); _canvas.Children.Add(element);
    }
    private void Line(double x1, double y1, double x2, double y2, Brush brush, bool dashed = false)
    {
        var line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = 1, IsHitTestVisible = false };
        if (dashed) line.StrokeDashArray = [4, 4];
        _canvas.Children.Add(line);
    }

    private string DetailTitle(CourtTimelineDetail mode) => mode switch
    {
        CourtTimelineDetail.Stages => Strings.StagesOnly,
        CourtTimelineDetail.Key => Strings.KeyEvents,
        _ => Strings.AllEvents,
    };

    private void FocusAppeals(string stageId)
    {
        _appealStageId = stageId;
        QueueRefresh();
    }

    private void RenderShell()
    {
        _root.Background = Brush("Surface");
        _root.Padding = CompactMode ? new Thickness(0, 0, 0, 4) : new Thickness(24, 6, 24, 16);
        _root.RowSpacing = CompactMode ? 8 : 16;
        _summary.Visibility = CompactMode ? Visibility.Collapsed : Visibility.Visible;
        _legend.Visibility = CompactMode ? Visibility.Collapsed : Visibility.Visible;
        _header.Visibility = ShowCaseHeader && Data is not null ? Visibility.Visible : Visibility.Collapsed;
        _case.Children.Clear(); _amount.Children.Clear();
        if (ShowCaseHeader && Data is { } data)
        {
            _case.Children.Add(Text((data.Number.Length > 0 ? string.Format(Culture, Strings.CaseNumber, data.Number) : "")
                + (data.Status.Length > 0 ? " · " + data.Status : ""), 12, "Brand"));
            _case.Children.Add(Text(data.Title, 22, bold: true));
            var subject = Text(data.Subject, 12, "Muted"); subject.TextWrapping = TextWrapping.Wrap;
            _case.Children.Add(subject);
            if (data.Amount.Length > 0) { _amount.Children.Add(Text(Strings.Amount, 11, "Muted")); _amount.Children.Add(Text(data.Amount, 22, bold: true)); }
        }
        _summary.Children.Clear();
        if (!CompactMode)
        {
            _summary.Children.Add(Text(Strings.Progress, 14, bold: true));
            _summary.Children.Add(Text(string.Format(Culture, Strings.Counts, _layout?.Rows.Count(row => row.Stage is not null) ?? 0,
                _layout?.Rows.Sum(r => r.Events.Count + r.OverflowEvents.Count) ?? 0), 11, "Muted"));
        }
        bool narrow = !CompactMode && ActualWidth < 780;
        Grid.SetColumn(_actions, narrow ? 0 : 1); Grid.SetRow(_actions, narrow ? 1 : 0);
        Grid.SetColumnSpan(_summary, narrow ? 2 : 1); Grid.SetColumnSpan(_actions, narrow ? 2 : 1);
        _actions.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        _detailButton.Content = DetailTitle(Detail);
        _closeAppeals.Visibility = _appealStageId is null ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(_detailButton, Strings.Detail + " · " + DetailTitle(Detail));
        ToolTipService.SetToolTip(_detailButton, Strings.Detail);
        AutomationProperties.SetName(_closeAppeals, Strings.CloseAppealedActs);
        ToolTipService.SetToolTip(_closeAppeals, Strings.CloseAppealedActs);
        _fit.Content = Zoom == 1 ? Strings.Fit : $"{Zoom.ToString("0.#", Culture)}× · {Strings.Fit}";
        _zoomOut.IsEnabled = Zoom > 1; _zoomIn.IsEnabled = Zoom < 4;
        AutomationProperties.SetName(_fit, Strings.Fit);
        AutomationProperties.SetName(_zoomIn, Strings.ZoomIn); AutomationProperties.SetName(_zoomOut, Strings.ZoomOut);
        _frame.BorderBrush = Brush("Line"); _legend.Text = Strings.Legend; _legend.Foreground = Brush("Muted");
        ToolTipService.SetToolTip(_frame, Strings.Legend);
        _details.Background = Brush("Shell"); _details.BorderBrush = Brush("Line");
        _details.Visibility = ShowDetails ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderTimeline(CourtTimelineData data, TimelineLayout.Result layout)
    {
        double X(DateOnly date) => layout.X(date, data.Start);
        Put(new Border { Width = layout.Width, Height = 44, Background = Brush("Shell") }, 0, 0);
        var axis = Text(Strings.Axis, 10, "Muted", true); axis.Width = TimelineLayout.LabelWidth - 20;
        AutomationProperties.SetAutomationId(axis, "TimelineAxis"); Put(axis, 12, 15);
        var month = new DateOnly(data.Start.Year, data.Start.Month, 1);
        while (month < data.End)
        {
            var next = month.Year == 9999 && month.Month == 12 ? DateOnly.MaxValue : month.AddMonths(1);
            double left = X(month < data.Start ? data.Start : month);
            double right = X(next > data.End ? data.End : next);
            if (right - left >= 2) Line(left, 0, left, layout.Height, Brush("Line"));
            if (right - left >= 38)
            {
                var label = Text(month.ToString("MMM yyyy", Culture).TrimEnd('.'), 10, "Muted", true);
                label.Width = right - left; label.TextAlignment = TextAlignment.Center; Put(label, left, 15);
            }
            if (next <= month || next >= data.End) break;
            month = next;
        }
        if (layout.DayWidth >= 10)
        {
            for (int day = data.Start.DayNumber; day < data.End.DayNumber; day++)
            {
                var date = DateOnly.FromDayNumber(day);
                Line(X(date), 44, X(date), layout.Height, Brush("SubtleLine"));
                if (layout.DayWidth < 20) continue;
                var number = Text(date.Day.ToString(Culture), 9, "Muted");
                number.Width = layout.DayWidth; number.TextAlignment = TextAlignment.Center; Put(number, X(date), 46);
            }
        }
        var mark = TodayMark(data);
        if (mark.Date >= data.Start && mark.Date < data.End)
        {
            double point = X(mark.Date);
            var wash = new Rectangle
            {
                Width = layout.DayWidth, Height = Math.Max(0, layout.Height - 44), Fill = Brush("Now"),
                Opacity = _highContrast ? .32 : .14, IsHitTestVisible = false
            };
            Put(wash, point, 44);
            Line(point, 44, point, layout.Height, Brush("Now"), true);
            _todayLabel = Text("", 9, "Now", true);
            var label = new Border { Background = Brush("Surface"), Padding = new Thickness(5, 2, 5, 2),
                Child = _todayLabel, MaxWidth = 230 };
            Put(label, Math.Clamp(point + 6, TimelineLayout.LabelWidth, layout.Width - 236), 45);
        }
        foreach (var link in layout.Links) RenderLink(link);
        foreach (var row in layout.Rows) RenderRow(row);
    }

    private string LinkCaption(CourtTimelineLinkKind kind) =>
        kind switch
        {
            CourtTimelineLinkKind.Remand => Strings.RemandLink,
            CourtTimelineLinkKind.ReviewWindow => Strings.ReviewWindowLink,
            _ => Strings.AppealLink,
        };

    private void RenderLink(TimelineLayout.LinkPlacement link)
    {
        var color = Tone(link.Stage);
        var middleY = (link.EventY + link.StageY) / 2;
        var curve = new PathFigure { StartPoint = new Point(link.EventX, link.EventY), IsFilled = false };
        curve.Segments.Add(new BezierSegment
        {
            Point1 = new Point(link.EventX + link.Bend, middleY),
            Point2 = new Point(link.StageX + link.Bend, middleY),
            Point3 = new Point(link.StageX, link.StageY),
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(curve);
        var path = new Microsoft.UI.Xaml.Shapes.Path { Data = geometry, Stroke = color,
            StrokeThickness = 1.5, IsHitTestVisible = false };
        if (link.Link.Kind == CourtTimelineLinkKind.ReviewWindow) path.StrokeDashArray = [6, 4];
        else if (!link.Link.Confirmed) path.StrokeDashArray = [3, 3];
        Put(path, 0, 0);
        var direction = link.EventY < link.StageY ? -1 : 1;
        Line(link.StageX - 4, link.StageY + direction * 6, link.StageX, link.StageY, color);
        Line(link.StageX + 4, link.StageY + direction * 6, link.StageX, link.StageY, color);
        var caption = Text(LinkCaption(link.Link.Kind), 10, bold: true);
        caption.Foreground = color;
        caption.IsHitTestVisible = false;
        Put(caption, Math.Clamp((link.EventX + link.StageX) / 2 + link.Bend * 0.75 + 4, TimelineLayout.LabelWidth, _canvas.Width - 90), middleY);
    }

    private void RenderRow(TimelineLayout.Row row)
    {
        var stage = row.Stage;
        var color = Tone(stage);
        double y = row.Top;
        Line(0, y + row.Height - 16, _canvas.Width, y + row.Height - 16, Brush("Line"));
        var heading = stage?.Title ?? Strings.UnassignedEvents;
        var title = Text(heading, 12, bold: true); title.Width = TimelineLayout.LabelWidth - 28; Put(title, 16, y + 2);
        if (stage is not null)
        {
            var court = Text(stage.Court, 10, "Muted"); court.Width = TimelineLayout.LabelWidth - 28; Put(court, 16, y + 25);
            var status = Text(stage.Status, 10, stage.State == CourtStageState.Active ? "Brand" : "Muted");
            status.Width = TimelineLayout.LabelWidth - 28; Put(status, 16, y + 46);
        }
        if (stage is not null && row.Width > 0)
        {
            double tailLeft = row.LeadWidth + row.FactWidth;
            double tail = Math.Max(0, row.Width - tailLeft);
            var band = new Grid { Width = row.Width, Height = 52, Clip = new RectangleGeometry { Rect = new Rect(0, 0, row.Width, 52) } };
            if (row.FactWidth > 0)
            {
                bool roundLeft = row.LeadWidth < .5;
                bool roundRight = tail < .5;
                band.Children.Add(new Border
                {
                    Width = row.FactWidth, Height = 52, HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(row.LeadWidth, 0, 0, 0), Background = Tone(stage, true),
                    CornerRadius = new CornerRadius(roundLeft ? 5 : 0, roundRight ? 5 : 0, roundRight ? 5 : 0, roundLeft ? 5 : 0)
                });
            }
            void Hatch(double left, double width)
            {
                if (width <= .5) return;
                var hatch = new Canvas
                {
                    Width = width, Height = 52, Margin = new Thickness(left, 0, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false,
                    Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, 52) }
                };
                var strokes = new GeometryGroup();
                // Preserve the global hatch phase, but generate only visible strokes.
                for (double x = Math.Floor((left - 52) / 9) * 9; x < left + width; x += 9)
                    strokes.Children.Add(new LineGeometry { StartPoint = new(x - left, 52), EndPoint = new(x - left + 52, 0) });
                hatch.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = strokes, Stroke = color,
                    Opacity = _highContrast ? 1 : .16, StrokeThickness = 1 });
                band.Children.Add(hatch);
            }
            Hatch(0, row.LeadWidth);
            Hatch(tailLeft, tail);
            var selection = new CourtTimelineSelection(CourtTimelineItemKind.Stage, stage.Id);
            var outline = new Rectangle { Stroke = color, StrokeThickness = SelectedItem == selection ? 2 : 1, RadiusX = 5, RadiusY = 5, IsHitTestVisible = false };
            if (stage.State == CourtStageState.Potential) outline.StrokeDashArray = [5, 4];
            band.Children.Add(outline);
            var overlay = new Canvas { Width = row.Width, Height = 52 };
            void Divider(double x)
            {
                if (x <= .5 || x >= row.Width - .5) return;
                overlay.Children.Add(new Line
                {
                    X1 = x, X2 = x, Y1 = 4, Y2 = 48, Stroke = color, StrokeThickness = 1.5,
                    StrokeDashArray = [3, 3], IsHitTestVisible = false
                });
            }
            if (row.LeadWidth > .5) Divider(row.LeadWidth);
            if (tail > .5 && row.FactWidth > .5) Divider(tailLeft);
            if (row.Edge == TimelineLayout.StageEdge.Deadline && stage.Deadline is { } promised)
            {
                string until = string.Format(Culture, Strings.Until, Day(promised));
                string captionText = stage.DeadlineVia.Length > 0 ? stage.DeadlineVia + " · " + until : until;
                if (tail >= 28 + captionText.Length * 6.4)
                {
                    var caption = Text(captionText, 10, "Muted");
                    caption.IsHitTestVisible = false;
                    Canvas.SetLeft(caption, tailLeft + 8); Canvas.SetTop(caption, 18); overlay.Children.Add(caption);
                }
            }
            AddEdgeMarker(overlay, row, color);
            double textBudget = row.FactWidth > 40 ? tailLeft : row.Width;
            if (row.Edge != TimelineLayout.StageEdge.None) textBudget = Math.Min(textBudget, row.Width - 22);
            var copy = new StackPanel { Spacing = 3, Margin = new Thickness(12, 7, 10, 5), MaxWidth = Math.Max(36, textBudget - 18) };
            var bandTitle = Text(stage.Title, 12, bold: true); bandTitle.Foreground = color; copy.Children.Add(bandTitle);
            copy.Children.Add(Text($"{Day(row.VisualStart)} — {Day(row.VisualEnd)}" + (stage.State == CourtStageState.Potential ? " · " + (string.IsNullOrWhiteSpace(stage.Status) ? Strings.Potential : stage.Status) : ""), 10, "Muted"));
            band.Children.Add(copy);
            band.Children.Add(overlay);
            var button = ItemButton(band, selection, $"{stage.Title}, {stage.Status}, {row.VisualStart.ToString("D", Culture)} — {row.VisualEnd.ToString("D", Culture)}", stage.Note);
            button.Padding = new Thickness(0); button.MinWidth = 0; button.MinHeight = 0; button.BorderThickness = new Thickness(0);
            button.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            _selectionVisuals.Add((button, selection, stage, outline, null));
            Put(button, row.Left, y);
        }
        foreach (var placement in row.Events)
        {
            var item = placement.Event;
            double labelTop = y + 69 + placement.Lane * 44;
            Line(placement.Point, y + 53, placement.Point, labelTop + 6, color, item.Planned);
            Put(new Ellipse { Width = 8, Height = 8, Fill = item.Planned ? Brush("Surface") : color, Stroke = color, StrokeThickness = 1.5 }, placement.Point - 4, y + 60);
            var selection = new CourtTimelineSelection(CourtTimelineItemKind.Event, item.Id);
            var copy = new StackPanel { Spacing = 2 };
            copy.Children.Add(Text(Day(item.Date) + (item.Time is { Length: > 0 } time ? " · " + time : ""), 9, "Muted"));
            var eventTitle = Text(item.Title, 10, bold: selection == SelectedItem);
            copy.Children.Add(eventTitle);
            var button = ItemButton(copy, selection, $"{item.Title}, {item.Date.ToString("D", Culture)} {item.Time}, {(item.Planned ? Strings.Planned : Strings.Occurred)}", item.Note ?? "");
            button.Width = TimelineLayout.EventWidth; button.Height = 40;
            button.Padding = new Thickness(7, 3, 7, 3); button.CornerRadius = new CornerRadius(4);
            button.Background = Brush(selection == SelectedItem ? "Today" : "Surface");
            button.BorderBrush = selection == SelectedItem ? color : Brush("Line");
            button.BorderThickness = new Thickness(selection == SelectedItem ? 2 : 1);
            _selectionVisuals.Add((button, selection, stage, null, eventTitle));
            Canvas.SetZIndex(button, 2); Put(button, placement.Left, labelTop);
        }
        if (row.OverflowEvents.Count > 0)
        {
            // Keep every event date on the axis even when its label is in the menu.
            if (_layout is { } layout && Data is { } data)
            {
                foreach (bool planned in new[] { false, true })
                {
                    var dots = new GeometryGroup { FillRule = FillRule.Nonzero };
                    foreach (var item in row.OverflowEvents.Where(e => e.Planned == planned))
                    {
                        double point = layout.X(item.Date, data.Start) + layout.DayWidth / 2;
                        dots.Children.Add(new EllipseGeometry { Center = new(point, y + 64), RadiusX = 4, RadiusY = 4 });
                    }
                    if (dots.Children.Count > 0)
                        Put(new Microsoft.UI.Xaml.Shapes.Path { Data = dots, Fill = planned ? Brush("Surface") : color,
                            Stroke = color, StrokeThickness = 1.5, IsHitTestVisible = false }, 0, 0);
                }
            }
            var button = new Button
            {
                Content = string.Format(Culture, Strings.MoreEvents, row.OverflowEvents.Count),
                Height = 36, MaxWidth = _canvas.Width - TimelineLayout.LabelWidth - 8,
                Tag = stage?.Id
            };
            AutomationProperties.SetAutomationId(button, stage is null ? "CourtTimeline.UnassignedOverflow" : $"CourtTimeline.Overflow.{stage.Id}");
            AutomationProperties.SetName(button, $"{heading}, {button.Content}");
            button.Click += (_, _) => ShowOverflow(button, row);
            _overflowButtons.Add((button, row));
            Put(button, TimelineLayout.LabelWidth, y + 69 + TimelineLayout.MaxEventLanes * 44);
        }
    }

    private void ShowOverflow(Button anchor, TimelineLayout.Row row)
    {
        // Create menu items only on demand, never as part of the timeline's layout pass.
        var menu = new MenuFlyout();
        foreach (var item in row.OverflowEvents)
        {
            var selection = new CourtTimelineSelection(CourtTimelineItemKind.Event, item.Id);
            var entry = new MenuFlyoutItem
            {
                Text = $"{item.Date.ToString("d MMM yyyy", Culture)} {item.Time} · {item.Title}"
            };
            AutomationProperties.SetAutomationId(entry, $"CourtTimeline.Event.{item.Id}");
            AutomationProperties.SetName(entry, entry.Text);
            entry.Click += (_, _) => SelectedItem = selection;
            menu.Items.Add(entry);
        }
        menu.ShowAt(anchor);
    }

    private void UpdateSelectionVisuals()
    {
        foreach (var visual in _selectionVisuals)
        {
            bool selected = SelectedItem == visual.Selection;
            if (visual.Outline is { } outline) outline.StrokeThickness = selected ? 2 : 1;
            else
            {
                visual.Button.Background = Brush(selected ? "Today" : "Surface");
                visual.Button.BorderBrush = selected ? Tone(visual.Stage) : Brush("Line");
                visual.Button.BorderThickness = new Thickness(selected ? 2 : 1);
                if (visual.Title is { } title) title.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
        foreach (var (button, row) in _overflowButtons)
        {
            bool selected = SelectedItem is { Kind: CourtTimelineItemKind.Event } selection
                && row.OverflowEvents.Any(item => item.Id == selection.Id);
            button.BorderBrush = selected ? Tone(row.Stage) : Brush("Line");
            button.BorderThickness = new Thickness(selected ? 2 : 1);
        }
    }

    private void UpdateTodayCaption()
    {
        if (_todayLabel is null || Data is not { } data) return;
        var mark = TodayMark(data);
        _todayLabel.Text = mark.Time is { } time
            ? $"{Day(mark.Date)} · {time.ToString("t", Culture)} · {Strings.Today}"
            : $"{Day(mark.Date)} · {Strings.Today}";
    }

    private readonly record struct TodayMarker(DateOnly Date, TimeOnly? Time);
    private static TodayMarker TodayMark(CourtTimelineData data)
    {
        if (data.Today is { } pinned) return new(pinned, data.Now);
        var now = DateTime.Now;
        return new(DateOnly.FromDateTime(now), TimeOnly.FromDateTime(now));
    }

    private void AddEdgeMarker(Canvas overlay, TimelineLayout.Row row, Brush color)
    {
        if (row.Stage is not { } stage) return;
        FrameworkElement glyph;
        string tip;
        switch (row.Edge)
        {
            case TimelineLayout.StageEdge.Deadline when stage.Deadline is { } deadline:
                glyph = new Ellipse
                {
                    Width = 14, Height = 14, Fill = Brush("Surface"), Stroke = color,
                    StrokeThickness = 1.5, StrokeDashArray = [2, 2]
                };
                tip = stage.DeadlineVia.Length > 0
                    ? string.Format(Culture, Strings.DeadlineHint, deadline.ToString("d MMM yyyy", Culture), stage.DeadlineVia)
                    : string.Format(Culture, Strings.Until, deadline.ToString("d MMM yyyy", Culture));
                break;
            case TimelineLayout.StageEdge.Expired when stage.Deadline is { } deadline:
                glyph = EdgeBadge("!", Brush("Now"));
                tip = string.Format(Culture, Strings.OverdueHint, deadline.ToString("d MMM yyyy", Culture));
                break;
            case TimelineLayout.StageEdge.Open:
                glyph = EdgeBadge("›", Brush("Muted"));
                tip = Strings.OpenEdgeHint;
                break;
            default:
                return;
        }
        ToolTipService.SetToolTip(glyph, tip);
        Canvas.SetLeft(glyph, Math.Max(0, row.Width - 22));
        Canvas.SetTop(glyph, 19);
        overlay.Children.Add(glyph);
    }

    private Grid EdgeBadge(string glyph, Brush stroke)
    {
        var badge = new Grid { Width = 16, Height = 16 };
        badge.Children.Add(new Ellipse { Fill = Brush("Surface"), Stroke = stroke, StrokeThickness = 1.5 });
        var text = Text(glyph, 11, "Text", true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Foreground = stroke;
        badge.Children.Add(text);
        return badge;
    }

    private string StageRange(CourtStage stage)
    {
        string start = stage.Start.ToString("d MMM yyyy", Culture);
        if (stage.State == CourtStageState.Completed || stage.Closed is not null)
        {
            var end = stage.Closed ?? stage.Deadline ?? stage.Start;
            return $"{start} — {end.ToString("d MMM yyyy", Culture)}";
        }
        if (stage.Deadline is { } deadline)
        {
            string until = string.Format(Culture, Strings.Until, deadline.ToString("d MMM yyyy", Culture));
            string range = stage.DeadlineVia.Length > 0 ? $"{start} — {until} · {stage.DeadlineVia}" : $"{start} — {until}";
            return stage.State == CourtStageState.Potential ? range + " · " + Strings.Potential : range;
        }
        return stage.State == CourtStageState.Potential ? $"{start} · {Strings.Potential}" : $"{start} — {Strings.OpenEdgeHint}";
    }

    private Button ItemButton(UIElement content, CourtTimelineSelection selection, string name, string note)
    {
        var button = new Button { Content = content, Tag = selection, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetAutomationId(button, $"CourtTimeline.{selection.Kind}.{selection.Id}");
        ToolTipService.SetToolTip(button, note is { Length: > 0 } ? name + "\n" + note : name);
        if (selection.Kind == CourtTimelineItemKind.Stage && HasAppealsTo(selection.Id))
        {
            var menu = new MenuFlyout();
            var show = new MenuFlyoutItem { Text = Strings.ShowAppealedActs };
            show.Click += (_, _) => FocusAppeals(selection.Id);
            menu.Items.Add(show);
            button.ContextFlyout = menu;
        }
        button.Click += (_, _) => SelectedItem = selection;
        return button;
    }

    private bool HasAppealsTo(string stageId) => Data?.Links.Any(l => l.Kind == CourtTimelineLinkKind.Appeal && l.StageId == stageId) == true;

    private void RenderDetails()
    {
        if (!ShowDetails) { _details.Child = null; return; }
        var copy = new StackPanel { Spacing = 6 };
        var selection = SelectedItem;
        var item = selection?.Kind == CourtTimelineItemKind.Event ? Data?.Events.FirstOrDefault(e => e.Id == selection.Id) : null;
        var stage = selection?.Kind == CourtTimelineItemKind.Stage ? Data?.Stages.FirstOrDefault(s => s.Id == selection.Id) : null;
        void Add(string value, double size, string brush = "Text", bool bold = false)
        {
            if (string.IsNullOrEmpty(value)) return;
            var text = Text(value, size, brush, bold); text.TextWrapping = TextWrapping.Wrap; copy.Children.Add(text);
        }
        if (item is not null)
        {
            Add(item.Kind + " · " + (item.Planned ? Strings.Planned : Strings.Occurred), 10, "Brand");
            Add(item.Title, 15, bold: true); Add(item.Date.ToString("D", Culture) + (item.Time is { Length: > 0 } time ? " · " + time : ""), 12, "Muted");
            Add(item.Location, 12, bold: true); Add(item.Note, 12, "Muted");
            if (Data is { } data)
                foreach (var link in data.Links.Where(link => link.EventId == item.Id))
                    Add($"{LinkCaption(link.Kind)}: {data.Stages.FirstOrDefault(stage => stage.Id == link.StageId)?.Title}", 12, "Brand");
        }
        else if (stage is not null)
        {
            Add(Strings.Stage + " · " + stage.Status, 10, "Brand"); Add(stage.Title, 15, bold: true);
            if (stage.PossibleFrom is { } possible)
                Add(string.Format(Culture, Strings.PossibleFrom, possible.ToString("d MMM yyyy", Culture)), 12, "Muted");
            if (HasAppealsTo(stage.Id))
            {
                var show = new Button { Content = Strings.ShowAppealedActs };
                show.Click += (_, _) => FocusAppeals(stage.Id);
                copy.Children.Add(show);
            }
            Add(StageRange(stage), 12, "Muted");
            Add(stage.Court, 12, bold: true); Add(stage.Note, 12, "Muted");
        }
        else Add(Strings.SelectItem, 12, "Muted");
        _details.Child = new ScrollViewer { Content = copy, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
}
