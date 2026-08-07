// SPDX-License-Identifier: GPL-3.0-or-later
// by bitzuka <bitzuka.koutnet@gmail.com>
// author of project IvanSobolev https://github.com/IvanSobolev

namespace Neo3dEngine.LowLevel;

public class DisplayManager : IDisplaysManagerAsync
{
    public RenderData FindClosestIntersection(Ray ray, List<IDisplays> displays)
    {
        RenderData closestData = RenderData.NoRender;

        foreach (var display in displays)
        {
            var currentData = display.GetRenderData(ray);
            if (currentData.Intersection > -1)
            {
                if (closestData.Intersection == -1 || currentData.Intersection < closestData.Intersection)
                {
                    closestData = currentData;
                }
            }
        }
        return closestData;
    }
}
