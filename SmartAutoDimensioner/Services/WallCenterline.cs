using Autodesk.Revit.DB;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// A wall's true centerline: halfway between its two side faces. A wall's location line can be on a finish or
/// core face ("Location Line: Finish Face: Interior"), so the location line alone is off by up to half the
/// wall's width; the planner and the reference finder both use this line instead.
/// </summary>
public static class WallCenterline
{
    /// <summary>The wall's centerline in plan, or its location line when the side faces can't be read (e.g. a curtain wall).</summary>
    public static Line? Of(Wall wall)
    {
        if (wall.Location is not LocationCurve { Curve: Line location })
        {
            return null;
        }

        double offset = Offset(wall, location);
        XYZ shift = wall.Orientation * offset;
        return Math.Abs(offset) < 1e-9 ? location : Line.CreateBound(location.GetEndPoint(0) + shift, location.GetEndPoint(1) + shift);
    }

    /// <summary>How far the center is from the location line along the wall's orientation (feet); 0 when the faces can't be read.</summary>
    private static double Offset(Wall wall, Line location)
    {
        try
        {
            if (Side(wall, ShellLayerType.Exterior) is { } exterior && Side(wall, ShellLayerType.Interior) is { } interior)
            {
                XYZ o = location.GetEndPoint(0);
                XYZ n = wall.Orientation;
                return ((exterior.Origin - o).DotProduct(n) + (interior.Origin - o).DotProduct(n)) / 2;
            }
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // a wall without readable side faces keeps its location line
        }

        return 0;
    }

    private static PlanarFace? Side(Wall wall, ShellLayerType side) =>
        HostObjectUtils.GetSideFaces(wall, side).Select(r => wall.GetGeometryObjectFromReference(r)).OfType<PlanarFace>()
            .FirstOrDefault(f => Math.Abs(f.FaceNormal.DotProduct(wall.Orientation)) > 0.9999);
}
