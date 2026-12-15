using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Ked.Presentation.Core;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;

namespace Mt.App.Views;

public sealed partial class ViewportView
{
    private static readonly IBrush Background = new SolidColorBrush(Color.FromArgb(255, 16, 16, 22));
    private static readonly IBrush StageBrush = new SolidColorBrush(Color.FromArgb(255, 44, 44, 58));
    private static readonly Pen StagePen = new(new SolidColorBrush(Color.FromArgb(120, 148, 163, 184)), 1);
    private static readonly Pen PlaceholderPen = new(new SolidColorBrush(Color.FromArgb(200, 226, 232, 240)), 1.5, DashStyle.Dash);
    private static readonly IBrush PlaceholderFill = new SolidColorBrush(Color.FromArgb(40, 226, 232, 240));
    private static readonly Pen XAxisPen = new(new SolidColorBrush(Color.FromArgb(230, 248, 113, 113)), 2);
    private static readonly Pen YAxisPen = new(new SolidColorBrush(Color.FromArgb(230, 74, 222, 128)), 2);
    private static readonly IBrush PivotBrush = new SolidColorBrush(Color.FromArgb(240, 250, 204, 21));
    private static readonly Pen GridMinorPen = new(new SolidColorBrush(Color.FromArgb(23, 255, 255, 255)), 1);
    private static readonly Pen GridMajorPen = new(new SolidColorBrush(Color.FromArgb(49, 255, 255, 255)), 1);
    private static readonly Pen WorldXPen = new(new SolidColorBrush(Color.FromArgb(200, 0xE2, 0x4C, 0x3F)), 1.5);
    private static readonly Pen WorldYPen = new(new SolidColorBrush(Color.FromArgb(200, 0x5E, 0xC6, 0x5A)), 1.5);
    private static readonly Pen ObjectOutlinePen = new(new SolidColorBrush(Color.FromArgb(180, 0x9E, 0xB4, 0xFF)), 1, DashStyle.Dash);
    private static readonly Pen SelectedObjectPen = new(new SolidColorBrush(Color.FromArgb(230, 0xF9, 0xD7, 0x1C)), 1.5);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.FromArgb(200, 203, 213, 225));
    private static readonly IBrush GizmoCenterBrush = new SolidColorBrush(Color.FromArgb(230, 250, 204, 21));
    private static readonly IBrush GizmoXBrush = new SolidColorBrush(Color.FromArgb(240, 248, 113, 113));
    private static readonly IBrush GizmoYBrush = new SolidColorBrush(Color.FromArgb(240, 74, 222, 128));
    private static readonly Pen GizmoRingPen = new(new SolidColorBrush(Color.FromArgb(230, 96, 165, 250)), 2);
    private static readonly Pen PendingPen = new(new SolidColorBrush(Color.FromArgb(220, 251, 146, 60)), 1.5, DashStyle.Dash);
    private static readonly IBrush OutsideBrush = new SolidColorBrush(Color.FromArgb(185, 58, 58, 66));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Background, new Rect(Bounds.Size));
        Rect stage = StageRect;
        context.FillRectangle(StageBrush, stage);
        context.DrawRectangle(StagePen, stage);

        if (ShowGrid && !CleanPreview)
        {
            using (context.PushClip(stage))
            {
                DrawWorld(context, stage);
            }
        }

        if (ShownEmoji is not null)
        {
            if (EmojiNow() is { } emoji) RenderEmoji(context, stage, emoji);
            return;
        }

        if (_template is not null && CurrentPose() is { } pose) RenderScene(context, stage, pose);
        else
        {
            DrawLabel(context, _rig is null ? "리그 덤프(rig-schemas.json)를 실으면 오브젝트가 선다." : "씬에 오브젝트가 없다 — 왼쪽 '씬'에서 추가한다.", new Point(stage.X + 10, stage.Y + 10));
        }
    }

    private void RenderScene(DrawingContext context, Rect stage, RectNodeTree pose)
    {
        // 오브젝트는 무대 밖도 그대로 그리고, 카메라에 안 잡히는 바깥을 회색으로 덮어 가른다. 축·손잡이는 그 위에.
        var guides = CleanPreview ? default : DrawGuides(context);
        DrawObjects(context, pose);
        DrawOutside(context, stage);
        context.DrawRectangle(StagePen, stage);
        if (CleanPreview) return;
        DrawGuideLabels(context, guides);

        if (ShownClip is { } shown)
        {
            if (EditMotion is { } editing && ContextEntry is { } entry)
            {
                DrawEditOverlay(context, pose);
                if (!ContextInHeader) DrawLabel(context, $"클립 {shown.Name} › {editing.Name} @ {entry.Block.At:0.###}s · {MotionModeLabel.Of(entry.Block.Mode)} — 이 블록의 모션에 키가 놓인다", new Point(stage.X + 8, stage.Y + 6));
                return;
            }

            if (!ContextInHeader) DrawLabel(context, $"클립 {shown.Name} · {Clock.Duration:0.###}s · 출연 {shown.Roles.Count}", new Point(stage.X + 8, stage.Y + 6));
            return;
        }

        DrawEditOverlay(context, pose);
        if (ContextInHeader) return;
        MotionAsset? motion = Motion;
        string objectLabel = SelectedObject is { } so ? $"{so.Id} ({so.Rig} · {so.Layer})" : "오브젝트 없음";
        string motionLabel = motion is null
            ? "모션 없음"
            : $"{motion.Name} · {(motion.End == MotionEnd.Restore ? "restore — 끝에서 시작 상태로" : "commit — 마지막 키가 남는다")}"
              + (SelectedObject is { } wearer && !CanWear(wearer) ? " · 이 오브젝트의 리그에는 안 맞는다" : "");
        DrawLabel(context, $"{objectLabel} · {motionLabel}", new Point(stage.X + 8, stage.Y + 6));
    }

    private void DrawEditOverlay(DrawingContext context, RectNodeTree pose)
    {
        if (ShowHandles)
        {
            DrawAxes(context, pose);
            DrawGizmo(context, pose);
        }
        DrawDragValues(context);
    }

    private void RenderEmoji(DrawingContext context, Rect stage, EmojiFrameView now)
    {
        SceneObject? host = now.Host;
        DrawObjects(context, now.Tree, host);

        if (host is not null && _emojiShowHost && !HasPortrait(host))
        {
            DrawEmojiHostSilhouette(context, now.Tree, _emojiLocators.Resolve(host.Character));
        }

        // 로케이터(이모지가 서는 자리 — 인물의 머리) — 작은 십자.
        if (!CleanPreview)
        {
            Point locator = ToControl(now.Tree.TransformPoint(EmojiKeyPrefix + RigSchemaLoader.RootKey, Vec3.Zero).XY);
            context.DrawLine(LocatorPen, new Point(locator.X - 6, locator.Y), new Point(locator.X + 6, locator.Y));
            context.DrawLine(LocatorPen, new Point(locator.X, locator.Y - 6), new Point(locator.X, locator.Y + 6));
        }

        if (now.Visible)
        {
            foreach (EmojiRigPose rig in now.Rigs)
            {
                Quad quad = EmojiQuad(now.Tree, rig);
                Point topLeft = ToControl(quad.TopLeft);
                Point topRight = ToControl(quad.TopRight);
                Point bottomLeft = ToControl(quad.BottomLeft);
                Point bottomRight = ToControl(quad.BottomRight);
                var outline = new PolylineGeometry(new[] { topLeft, topRight, bottomRight, bottomLeft, topLeft }, true);
                Bitmap? bitmap = rig.ImagePath is { } path && _emojiImages.TryGetValue(path, out Bitmap? b) ? b : null;

                using (context.PushOpacity(Math.Clamp(now.Alpha * rig.Alpha, 0f, 1f)))
                {
                    if (bitmap is null)
                    {
                        context.DrawGeometry(PlaceholderFill, PlaceholderPen, outline);
                        context.DrawLine(PlaceholderPen, topLeft, bottomRight);
                        context.DrawLine(PlaceholderPen, topRight, bottomLeft);
                    }
                    else
                    {
                        double w = bitmap.PixelSize.Width;
                        double h = bitmap.PixelSize.Height;
                        var matrix = new Matrix(
                            (topRight.X - topLeft.X) / w, (topRight.Y - topLeft.Y) / w,
                            (bottomLeft.X - topLeft.X) / h, (bottomLeft.Y - topLeft.Y) / h,
                            topLeft.X, topLeft.Y);

                        using (context.PushTransform(matrix))
                        {
                            context.DrawImage(bitmap, new Rect(0, 0, w, h));
                        }
                    }
                }

                if (!_emojiLife && !CleanPreview)
                {
                    context.DrawGeometry(null, _selectedEmojiRigs.Contains(rig.Rig) ? SelectedEmojiRigPen : EmojiRigPen, outline);
                    DrawLabel(context, rig.Rig + (rig.Sprite is null ? "" : $" · {rig.Sprite}"), new Point(Math.Min(topLeft.X, bottomLeft.X) + 2, Math.Max(bottomLeft.Y, bottomRight.Y) + 2));
                }
            }
        }

        DrawOutside(context, stage);
        context.DrawRectangle(StagePen, stage);
        if (CleanPreview) return;
        DrawEmojiGizmo(context, now);

        // 고르는 상자.
        if (_emojiBox is { Moved: true } box)
        {
            context.DrawRectangle(BoxFill, EmojiRigPen, new Rect(box.Start, box.Now).Normalize());
        }
        DrawLabel(context, now.Label, new Point(stage.X + 8, stage.Y + 6));

        // 지금 도구로 무엇을 끌면 무엇이 바뀌는가 — 보기를 이모지에 맞추면 무대의 글은 화면 밖이라, 뷰포트의 왼쪽 아래에 붙박아 적는다.
        if (EmojiEditNote() is { Length: > 0 } note)
        {
            DrawLabel(context, note, new Point(8, Math.Max(0, Bounds.Height - 20)));
        }
    }

    /// <summary>무대 프레임 바깥(카메라가 안 잡는 곳)을 회색으로 덮는다 — 네 띠.</summary>
    private void DrawOutside(DrawingContext context, Rect stage)
    {
        var bounds = new Rect(Bounds.Size);
        double left = Math.Max(bounds.X, stage.X);
        double right = Math.Min(bounds.Right, stage.Right);
        double top = Math.Max(bounds.Y, stage.Y);
        double bottom = Math.Min(bounds.Bottom, stage.Bottom);

        if (right <= left || bottom <= top)
        {
            context.FillRectangle(OutsideBrush, bounds);
            return;
        }

        context.FillRectangle(OutsideBrush, new Rect(bounds.X, bounds.Y, bounds.Width, top - bounds.Y));
        context.FillRectangle(OutsideBrush, new Rect(bounds.X, bottom, bounds.Width, bounds.Bottom - bottom));
        context.FillRectangle(OutsideBrush, new Rect(bounds.X, top, left - bounds.X, bottom - top));
        context.FillRectangle(OutsideBrush, new Rect(right, top, bounds.Right - right, bottom - top));
    }

    /// <summary>월드 축·격자·무대 프레임 — 루트 공간(가운데 원점·y 위, px). 가는 선 1u(기준 폭/48), 굵은 선 5u.</summary>
    private void DrawWorld(DrawingContext context, Rect stage)
    {
        double unit = _stageSize.X / 48.0;
        double scale = stage.Width / _stageSize.X;
        double unitPx = unit * scale;

        if (unitPx >= 4)
        {
            Point origin = ToControl(Vec2.Zero);
            int countX = (int)Math.Ceiling(_stageSize.X / 2 / unit) + 1;
            int countY = (int)Math.Ceiling(_stageSize.Y / 2 / unit) + 1;

            for (int i = -countX; i <= countX; i++)
            {
                double x = origin.X + i * unitPx;
                context.DrawLine(i % 5 == 0 ? GridMajorPen : GridMinorPen, new Point(x, stage.Y), new Point(x, stage.Bottom));
            }

            for (int j = -countY; j <= countY; j++)
            {
                double y = origin.Y - j * unitPx;
                context.DrawLine(j % 5 == 0 ? GridMajorPen : GridMinorPen, new Point(stage.X, y), new Point(stage.Right, y));
            }

            context.DrawLine(WorldXPen, new Point(stage.X, origin.Y), new Point(stage.Right, origin.Y));
            context.DrawLine(WorldYPen, new Point(origin.X, stage.Y), new Point(origin.X, stage.Bottom));
            context.DrawEllipse(null, new Pen(PivotBrush, 1), origin, 5, 5);
            if (!ContextInHeader) DrawLabel(context, $"0,0 · 1u = {unit:0}px", new Point(origin.X + 6, origin.Y + 4));
        }

        context.DrawRectangle(StagePen, stage);
    }

    private void DrawObjects(DrawingContext context, RectNodeTree pose, SceneObject? host = null)
    {
        SceneAsset? scene = Scene;

        if (scene is null)
        {
            return;
        }

        foreach (SceneObject o in scene.DrawOrder())
        {
            if (!o.Visible)
            {
                continue;
            }

            DrawObject(context, pose, o, selected: !CleanPreview && o.Id == _selectedObjectId, emojiHost: host?.Id == o.Id);
        }
    }

    private void DrawObject(DrawingContext context, RectNodeTree pose, SceneObject o, bool selected, IBrush? tint = null, bool emojiHost = false)
    {
        // 이모지를 보는 중의 인물 — 감췄으면 그리지 않는다.
        if (emojiHost && !_emojiShowHost)
        {
            return;
        }

        string? imageKey = ScenePreview.ImageKeyOf(pose, o);

        if (imageKey is null)
        {
            // 그림 노드가 없는 리그(배경 등): 루트 rect 윤곽과 이름.
            string rootKey = ScenePreview.RootKeyOf(o);

            if (!pose.Contains(rootKey))
            {
                return;
            }

            Quad root = PortraitLayout.RectQuad(pose, rootKey);
            Point a = ToControl(root.BottomLeft);
            Point b = ToControl(root.BottomRight);
            Point c = ToControl(root.TopRight);
            Point d = ToControl(root.TopLeft);
            context.DrawGeometry(null, selected ? SelectedObjectPen : ObjectOutlinePen, new PolylineGeometry(new[] { a, b, c, d, a }, true));
            if (!ContextInHeader) DrawLabel(context, $"{o.Id} ({o.Rig})", new Point(Math.Min(a.X, d.X) + 4, Math.Min(c.Y, d.Y) + 4));
            return;
        }

        Quad quad = PortraitLayout.VisualQuad(pose, imageKey, AspectOf(o));
        Point topLeft = ToControl(quad.TopLeft);
        Point topRight = ToControl(quad.TopRight);
        Point bottomLeft = ToControl(quad.BottomLeft);
        Point bottomRight = ToControl(quad.BottomRight);
        _portraits.TryGetValue(o.Id, out Bitmap? portrait);

        // 왼쪽을 보는 인물로 보는 중이면 초상도 뒤집는다(런타임이 인물을 뒤집는 것 — 가로 배율 −1).
        if (emojiHost && _emojiFacingLeft)
        {
            (topLeft, topRight) = (topRight, topLeft);
            (bottomLeft, bottomRight) = (bottomRight, bottomLeft);
        }

        if (portrait is null && emojiHost)
        {
            // 초상이 없는 인물 — 이모지의 그리기가 실루엣으로 보인다(자리표시 상자는 이모지를 가린다).
            return;
        }

        if (portrait is null)
        {
            var outline = new PolylineGeometry(new[] { topLeft, topRight, bottomRight, bottomLeft, topLeft }, true);
            if (tint is null) context.DrawGeometry(null, PlaceholderPen, outline);

            // 초상이 없다 — 빈 사각형만으로는 무엇이 캐릭터인지 모른다. 그 자리에 사람의 꼴(머리 · 몸)을 그려 둔다.
            // 사각형의 (u, v)로 그리므로 모션(이동 · 회전 · 크기)을 그대로 따라간다.
            Point At(double u, double v) => new(
                topLeft.X + (topRight.X - topLeft.X) * u + (bottomLeft.X - topLeft.X) * v,
                topLeft.Y + (topRight.Y - topLeft.Y) * u + (bottomLeft.Y - topLeft.Y) * v);

            var head = new Point[24];

            for (int i = 0; i < head.Length; i++)
            {
                double angle = Math.PI * 2 * i / head.Length;
                head[i] = At(0.5 + Math.Cos(angle) * 0.2, 0.17 + Math.Sin(angle) * 0.13);
            }

            Point[] body = { At(0.42, 0.3), At(0.58, 0.3), At(0.86, 0.44), At(0.9, 1), At(0.1, 1), At(0.14, 0.44) };
            context.DrawGeometry(tint ?? PlaceholderFill, null, new PolylineGeometry(head.Append(head[0]), true));
            context.DrawGeometry(tint ?? PlaceholderFill, null, new PolylineGeometry(body.Append(body[0]), true));
        }
        else
        {
            // 이미지 로컬 (0,0)-(w,h) → 화면 사각형 네 점. 직교 투영 아래서 평면 사각형의 변환은 아핀이라 세 점이면 정확하다.
            double w = portrait.PixelSize.Width;
            double h = portrait.PixelSize.Height;
            var matrix = new Matrix(
                (topRight.X - topLeft.X) / w, (topRight.Y - topLeft.Y) / w,
                (bottomLeft.X - topLeft.X) / h, (bottomLeft.Y - topLeft.Y) / h,
                topLeft.X, topLeft.Y);

            using (context.PushTransform(matrix))
            {
                var bounds = new Rect(0, 0, w, h);
                if (tint is null) context.DrawImage(portrait, bounds);
                else
                {
                    using (context.PushOpacityMask(new ImageBrush(portrait) { Stretch = Stretch.Fill }, bounds))
                        context.FillRectangle(tint, bounds);
                }
            }
        }

        if (selected)
        {
            context.DrawGeometry(null, SelectedObjectPen, new PolylineGeometry(new[] { topLeft, topRight, bottomRight, bottomLeft, topLeft }, true));
        }

        if (tint is null && !ContextInHeader) DrawLabel(context, o.Id, new Point(Math.Min(topLeft.X, bottomLeft.X) + 4, Math.Min(topLeft.Y, topRight.Y) + 4));
    }

    private void DrawAxes(DrawingContext context, RectNodeTree pose)
    {
        if (SelectedKey is not { } key || !pose.Contains(key))
        {
            return;
        }

        (Vec2 origin, Vec2 xEnd, Vec2 yEnd) = PortraitLayout.Axes(pose, key, 80f);
        Point o = ToControl(origin);
        context.DrawLine(XAxisPen, o, ToControl(xEnd));
        context.DrawLine(YAxisPen, o, ToControl(yEnd));
        context.DrawEllipse(PivotBrush, null, o, 4, 4);
        if (ShowNodeNames) DrawLabel(context, key, new Point(o.X + 6, o.Y + 6));
    }

    private void DrawGizmo(DrawingContext context, RectNodeTree pose)
    {
        if (SelectedKey is not { } gizmoKey || !pose.Contains(gizmoKey) || Manipulator == ManipulatorMode.Select)
        {
            return;
        }

        (Point center, Point xEnd, Point yEnd) = GizmoPoints(pose);

        if (_pending.Count > 0)
        {
            context.DrawEllipse(null, PendingPen, center, GizmoArm + 8, GizmoArm + 8);
        }

        switch (Manipulator)
        {
            case ManipulatorMode.Move:
                // 이동 = 화살표(마야). 가운데 네모는 자유 이동.
                context.DrawLine(XAxisPen, center, xEnd);
                context.DrawLine(YAxisPen, center, yEnd);
                context.DrawGeometry(GizmoXBrush, null, ArrowHead(center, xEnd));
                context.DrawGeometry(GizmoYBrush, null, ArrowHead(center, yEnd));
                context.FillRectangle(GizmoCenterBrush, new Rect(center.X - 6, center.Y - 6, 12, 12));
                break;
            case ManipulatorMode.Scale:
                // 배율 = 끝에 상자(마야). 가운데 상자는 양쪽 같이.
                context.DrawLine(XAxisPen, center, xEnd);
                context.DrawLine(YAxisPen, center, yEnd);
                context.FillRectangle(GizmoXBrush, new Rect(xEnd.X - 5, xEnd.Y - 5, 10, 10));
                context.FillRectangle(GizmoYBrush, new Rect(yEnd.X - 5, yEnd.Y - 5, 10, 10));
                context.FillRectangle(GizmoCenterBrush, new Rect(center.X - 6, center.Y - 6, 12, 12));
                break;
            case ManipulatorMode.Rotate:
                context.DrawEllipse(null, GizmoRingPen, center, GizmoArm, GizmoArm);
                context.DrawEllipse(GizmoCenterBrush, null, center, 4, 4);
                break;
        }
    }

    /// <summary>팔 끝의 화살촉(삼각형) — 길이 14, 폭 10, 끝이 팔 끝에 온다.</summary>
    private static PolylineGeometry ArrowHead(Point from, Point tip)
    {
        double dx = tip.X - from.X;
        double dy = tip.Y - from.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);

        if (length < 1e-6)
        {
            dx = 1;
            dy = 0;
            length = 1;
        }

        double ux = dx / length;
        double uy = dy / length;
        var back = new Point(tip.X - ux * 14, tip.Y - uy * 14);
        var left = new Point(back.X - uy * 5, back.Y + ux * 5);
        var right = new Point(back.X + uy * 5, back.Y - ux * 5);
        return new PolylineGeometry(new[] { tip, left, right, tip }, true);
    }

    /// <summary>매니퓰레이터의 중심과 x·y 팔 끝(컨트롤 좌표, 팔 길이는 화면 고정). 팔 방향은 노드의 축, 중심은 <see cref="GizmoAnchor"/>.</summary>
    private (Point Center, Point XEnd, Point YEnd) GizmoPoints(RectNodeTree pose)
    {
        (Vec2 origin, Vec2 xAxis, Vec2 yAxis) = PortraitLayout.Axes(pose, SelectedKey!, 100f);
        Vec2 anchor = GizmoAnchor(pose, SelectedKey!);
        Point center = ToControl(anchor);
        return (center, Along(center, ToControl(anchor + (xAxis - origin))), Along(center, ToControl(anchor + (yAxis - origin))));
    }

    private static Point Along(Point from, Point towards)
    {
        double dx = towards.X - from.X;
        double dy = towards.Y - from.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);

        if (length < 1e-6)
        {
            return new Point(from.X + GizmoArm, from.Y);
        }

        return new Point(from.X + dx / length * GizmoArm, from.Y + dy / length * GizmoArm);
    }

    private void DrawLabel(DrawingContext context, string text, Point at)
    {
        if (CleanPreview) return;
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 11, LabelBrush);
        context.DrawText(formatted, at);
    }

    private void DrawDragValues(DrawingContext context)
    {
        if (_dragPose is not { } pose) return;
        var (kind, axes) = ChangedAxes(_dragStartState, pose);
        if (axes.Count == 0) return;
        var values = axes.Select(axis =>
            $"{axis} {PoseEdit.Component(kind, _dragStartState, axis):0.###} → {PoseEdit.Component(kind, pose, axis):0.###}");
        EditorMarkers.DragLabel(context, new Rect(Bounds.Size), _dragPointer, string.Join(" · ", values));
    }
}
