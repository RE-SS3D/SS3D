#ifndef SS3D_TILE_CHART_INCLUDED
#define SS3D_TILE_CHART_INCLUDED

// Where a drawn point lies on the tile chart (TileChart.cs), the plane the gas atlas, the scorch texture and floor paint are read
// in. On the station that is the world. A shuttle flies and turns while its tiles keep their place on the chart, so a
// point on its hull is turned back to the tile it belongs to. Unset globals read zero: no shuttles, chart = world.

// Matches TileChart.MaxPublished.
#define SS3D_CHART_GRIDS 8

float _SS3DChartCount;
// From this x on the chart belongs to shuttles; the station has nothing there.
float _SS3DChartEdge;
// Per shuttle: root x, root z, cos and sin of its heading.
float4 _SS3DChartPose[SS3D_CHART_GRIDS];
// Its tiles on the chart: min x, min z, max x, max z (max exclusive).
float4 _SS3DChartRect[SS3D_CHART_GRIDS];
// xy: from its own coordinates to the chart's.
float4 _SS3DChartOffset[SS3D_CHART_GRIDS];
// One texel per tile: 1 where a hull has floor. Over a hole in it lies the station's space.
TEXTURE2D(_SS3DChartFloor);
// min x, min z, width, height in tiles.
float4 _SS3DChartFloorBounds;

// A world direction (xz) in the frame of a grid with this heading.
float2 TileChart_Turn(float2 directionWS, float2 heading)
{
    return float2(directionWS.x * heading.x - directionWS.y * heading.y,
                  directionWS.x * heading.y + directionWS.y * heading.x);
}

// positionWS (xz) on the chart, for the grid anchorWS lies on: a wall's outer face passes a point just inside the
// wall. heading turns directions along (TileChart_Turn).
float2 TileChart_From(float2 positionWS, float2 anchorWS, out float2 heading)
{
    heading = float2(1.0, 0.0);
    int count = min((int)_SS3DChartCount, SS3D_CHART_GRIDS);
    if (count <= 0)
        return positionWS;

    [loop]
    for (int i = 0; i < count; i++)
    {
        float4 pose = _SS3DChartPose[i];
        float4 area = _SS3DChartRect[i];
        float2 offset = _SS3DChartOffset[i].xy;
        float2 tile = floor(TileChart_Turn(anchorWS - pose.xy, pose.zw) + offset + 0.5);
        if (any(tile < area.xy) || any(tile >= area.zw))
            continue;

        int2 texel = int2(tile - _SS3DChartFloorBounds.xy);
        if (LOAD_TEXTURE2D_LOD(_SS3DChartFloor, texel, 0).r < 0.5)
            continue;

        heading = pose.zw;
        return TileChart_Turn(positionWS - pose.xy, pose.zw) + offset;
    }

    // Station space out where the chart is the shuttles': nothing there, not some shuttle's air.
    return positionWS.x < _SS3DChartEdge ? positionWS : float2(-1e5, -1e5);
}

float2 TileChart_From(float2 positionWS)
{
    float2 heading;
    return TileChart_From(positionWS, positionWS, heading);
}

// The way back: where in the world a point of the chart is now.
float2 TileChart_ToWorld(float2 chart)
{
    int count = min((int)_SS3DChartCount, SS3D_CHART_GRIDS);
    if (count <= 0 || chart.x < _SS3DChartEdge)
        return chart;

    [loop]
    for (int i = 0; i < count; i++)
    {
        float4 pose = _SS3DChartPose[i];
        float4 area = _SS3DChartRect[i];
        float2 tile = floor(chart + 0.5);
        if (all(tile >= area.xy) && all(tile < area.zw))
            return TileChart_Turn(chart - _SS3DChartOffset[i].xy, float2(pose.z, -pose.w)) + pose.xy;
    }

    return chart;
}

#endif
