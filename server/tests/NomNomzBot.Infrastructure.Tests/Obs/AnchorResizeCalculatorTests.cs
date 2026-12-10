// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using FluentAssertions;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Tests.Obs;

public sealed class AnchorResizeCalculatorTests
{
    private const double CanvasW = 1920;
    private const double CanvasH = 1080;

    private static SceneItemTransform Item(
        double x,
        double y,
        int alignment = 5,
        double scale = 1,
        double sw = 400,
        double sh = 300
    ) =>
        new()
        {
            PositionX = x,
            PositionY = y,
            ScaleX = scale,
            ScaleY = scale,
            Alignment = alignment,
            SourceWidth = sw,
            SourceHeight = sh,
        };

    private static (double X, double Y) AnchorPoint(SceneItemTransform t, ObsAnchor a)
    {
        (double l, double tp, double w, double h) = AnchorResizeCalculator.Box(t);
        return (l + a.FactorX * w, tp + a.FactorY * h);
    }

    public static IEnumerable<object[]> AllAnchors() =>
        ObsAnchor.All.Select(a => new object[] { a });

    [Theory]
    [MemberData(nameof(AllAnchors))]
    public void The_anchor_point_stays_put_for_every_anchor_when_the_box_grows(ObsAnchor anchor)
    {
        SceneItemTransform before = Item(900, 500, alignment: 5);
        (double bx, double by) = AnchorPoint(before, anchor);

        SceneItemTransform after = AnchorResizeCalculator.Resize(
            before,
            CanvasW,
            CanvasH,
            anchor,
            500,
            400
        );

        after.SourceWidth.Should().Be(500);
        after.SourceHeight.Should().Be(400);
        (double ax, double ay) = AnchorPoint(after, anchor);
        ax.Should().BeApproximately(bx, 0.001);
        ay.Should().BeApproximately(by, 0.001);
    }

    [Theory]
    [MemberData(nameof(AllAnchors))]
    public void The_anchor_point_stays_put_for_every_anchor_when_the_box_shrinks(ObsAnchor anchor)
    {
        SceneItemTransform before = Item(900, 500, alignment: 0);
        (double bx, double by) = AnchorPoint(before, anchor);

        SceneItemTransform after = AnchorResizeCalculator.Resize(
            before,
            CanvasW,
            CanvasH,
            anchor,
            200,
            100
        );

        (double ax, double ay) = AnchorPoint(after, anchor);
        ax.Should().BeApproximately(bx, 0.001);
        ay.Should().BeApproximately(by, 0.001);
    }

    [Fact]
    public void Top_left_growth_keeps_the_position_when_the_item_is_aligned_top_left()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(100, 50, alignment: 5),
            CanvasW,
            CanvasH,
            ObsAnchor.TopLeft,
            800,
            600
        );

        after.PositionX.Should().Be(100);
        after.PositionY.Should().Be(50);
    }

    [Fact]
    public void Bottom_right_growth_moves_the_position_up_and_left()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(1000, 600, alignment: 5),
            CanvasW,
            CanvasH,
            ObsAnchor.BottomRight,
            500,
            400
        );

        after.PositionX.Should().Be(1000 + 400 - 500);
        after.PositionY.Should().Be(600 + 300 - 400);
    }

    [Fact]
    public void A_hand_set_scale_is_kept_and_the_on_screen_size_follows_it()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(600, 600, alignment: 5, scale: 0.5),
            CanvasW,
            CanvasH,
            ObsAnchor.BottomRight,
            800,
            600
        );

        after.ScaleX.Should().Be(0.5);
        after.ScaleY.Should().Be(0.5);
        // on-screen box 200x150 grew to 400x300; the bottom right corner (800, 750) stayed.
        after.PositionX.Should().Be(600 + 200 - 400);
        after.PositionY.Should().Be(600 + 150 - 300);
    }

    [Fact]
    public void Crop_is_kept_and_counts_against_the_visible_size()
    {
        SceneItemTransform before = Item(100, 100, alignment: 5) with
        {
            CropLeft = 50,
            CropRight = 50,
            CropTop = 20,
            CropBottom = 20,
        };

        SceneItemTransform after = AnchorResizeCalculator.Resize(
            before,
            CanvasW,
            CanvasH,
            ObsAnchor.TopLeft,
            600,
            500
        );

        after.CropLeft.Should().Be(50);
        after.CropBottom.Should().Be(20);
        AnchorResizeCalculator.Box(after).Width.Should().Be(500);
        AnchorResizeCalculator.Box(after).Height.Should().Be(460);
        after.PositionX.Should().Be(100);
    }

    [Fact]
    public void Alignment_bits_are_read_as_left_right_top_bottom_and_centre()
    {
        // right (2) + bottom (8): the position is the bottom right corner of the box.
        (double l, double t, double w, double h) = AnchorResizeCalculator.Box(
            Item(1000, 800, alignment: 2 | 8)
        );
        l.Should().Be(600);
        t.Should().Be(500);
        w.Should().Be(400);
        h.Should().Be(300);

        // centre (0): the position is the middle of the box.
        (double cl, double ct, _, _) = AnchorResizeCalculator.Box(Item(1000, 800, alignment: 0));
        cl.Should().Be(800);
        ct.Should().Be(650);
    }

    [Fact]
    public void Growth_past_the_right_edge_uses_the_room_there_is()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(1700, 100, alignment: 5, sw: 100),
            CanvasW,
            CanvasH,
            ObsAnchor.TopLeft,
            800,
            300
        );

        after.SourceWidth.Should().Be(220);
        after.PositionX.Should().Be(1700);
    }

    [Fact]
    public void Growth_past_the_bottom_edge_uses_the_room_there_is()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(100, 700, alignment: 5),
            CanvasW,
            CanvasH,
            ObsAnchor.TopLeft,
            400,
            800
        );

        after.SourceHeight.Should().Be(380);
    }

    [Fact]
    public void Growth_past_the_left_edge_uses_the_room_there_is()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(300, 100, alignment: 5),
            CanvasW,
            CanvasH,
            ObsAnchor.TopRight,
            900,
            300
        );

        // the anchor is the top right corner at x=700; the box can grow left to 0 only.
        after.SourceWidth.Should().Be(700);
        after.PositionX.Should().Be(0);
    }

    [Fact]
    public void Growth_past_the_top_edge_uses_the_room_there_is()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(100, 100, alignment: 5),
            CanvasW,
            CanvasH,
            ObsAnchor.BottomLeft,
            400,
            900
        );

        after.SourceHeight.Should().Be(400);
        after.PositionY.Should().Be(0);
    }

    [Fact]
    public void A_centre_anchor_near_an_edge_grows_symmetrically_only_as_far_as_the_edge_allows()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(300, 400, alignment: 0),
            CanvasW,
            CanvasH,
            ObsAnchor.CenterCenter,
            1000,
            300
        );

        // the centre is at x=300, so the half width is at most 300.
        after.SourceWidth.Should().Be(600);
    }

    [Fact]
    public void A_box_already_crossing_the_right_edge_is_not_moved_and_does_not_grow_that_way()
    {
        SceneItemTransform before = Item(1800, 100, alignment: 5);

        SceneItemTransform after = AnchorResizeCalculator.Resize(
            before,
            CanvasW,
            CanvasH,
            ObsAnchor.TopLeft,
            900,
            300
        );

        after.PositionX.Should().Be(1800);
        after.SourceWidth.Should().Be(400);
    }

    [Fact]
    public void A_box_already_crossing_the_left_edge_is_not_moved_and_does_not_grow_that_way()
    {
        SceneItemTransform before = Item(-100, 100, alignment: 5);

        SceneItemTransform after = AnchorResizeCalculator.Resize(
            before,
            CanvasW,
            CanvasH,
            ObsAnchor.TopRight,
            900,
            300
        );

        // The right edge is the anchor at x=300; growing left would push further past 0.
        after.SourceWidth.Should().Be(400);
        after.PositionX.Should().Be(-100);
    }

    [Fact]
    public void A_wanted_size_that_fits_is_used_exactly_and_the_scale_is_not_touched()
    {
        SceneItemTransform after = AnchorResizeCalculator.Resize(
            Item(500, 500, alignment: 5, scale: 1.25),
            CanvasW,
            CanvasH,
            ObsAnchor.TopLeft,
            350,
            250
        );

        after.SourceWidth.Should().Be(350);
        after.SourceHeight.Should().Be(250);
        after.ScaleX.Should().Be(1.25);
    }

    [Fact]
    public void Flipped_zero_or_non_finite_scales_cannot_be_resized_safely()
    {
        AnchorResizeCalculator.IsSupported(Item(0, 0) with { ScaleX = -1 }).Should().BeFalse();
        AnchorResizeCalculator.IsSupported(Item(0, 0) with { ScaleY = -0.5 }).Should().BeFalse();
        AnchorResizeCalculator.IsSupported(Item(0, 0) with { ScaleX = 0 }).Should().BeFalse();
        AnchorResizeCalculator.IsSupported(Item(0, 0) with { ScaleY = 0 }).Should().BeFalse();
        AnchorResizeCalculator
            .IsSupported(Item(0, 0) with { ScaleX = double.NaN })
            .Should()
            .BeFalse();
        AnchorResizeCalculator
            .IsSupported(Item(0, 0) with { ScaleY = double.PositiveInfinity })
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Rotated_items_cannot_be_resized_safely_and_bounded_ones_are_made_unstretched()
    {
        AnchorResizeCalculator.IsSupported(Item(0, 0)).Should().BeTrue();
        AnchorResizeCalculator.IsSupported(Item(0, 0) with { Rotation = 90 }).Should().BeFalse();

        SceneItemTransform bounded = Item(0, 0) with
        {
            BoundsType = "OBS_BOUNDS_STRETCH",
            BoundsWidth = 2560,
            BoundsHeight = 1440,
        };
        AnchorResizeCalculator.IsSupported(bounded).Should().BeTrue();
        AnchorResizeCalculator.IsStretched(bounded).Should().BeTrue();
        SceneItemTransform unstretched = AnchorResizeCalculator.Unstretched(bounded);
        AnchorResizeCalculator.IsStretched(unstretched).Should().BeFalse();
        AnchorResizeCalculator
            .Box(unstretched)
            .Should()
            .Be((bounded.PositionX, bounded.PositionY, 2560d, 1440d));
    }
}
