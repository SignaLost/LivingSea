using System.Collections.Generic;

namespace LivingSea.Core;

/// <summary>Finds the separate bodies of water on a grid of ground heights; arithmetic only.</summary>
internal static class WetMap
{
    /// <summary>One body of water: cells below the water that touch each other.</summary>
    internal struct Body
    {
        internal int Cells;
        internal bool Open;
        internal float Deepest;
        internal int DeepX;
        internal int DeepY;
    }

    /// <summary>
    ///     Numbers each cell below the level by the body of water it belongs to, from 1, leaving 0 on dry and
    ///     unknown (NaN) cells. A body is open when it reaches the grid's edge or an unknown cell, so that it
    ///     may go on past what is known.
    /// </summary>
    internal static void Bodies(float[] ground, int width, int height, float level, int[] body, List<Body> bodies, Stack<int> work)
    {
        Bodies(ground, width, height, level, null, body, bodies, work);
    }

    /// <summary>
    ///     The same with a level of its own for each cell, for water that stands at different heights in
    ///     different places; a cell without a level (NaN) holds no water.
    /// </summary>
    internal static void Bodies(float[] ground, int width, int height, float[] levels, int[] body, List<Body> bodies, Stack<int> work)
    {
        Bodies(ground, width, height, 0f, levels, body, bodies, work);
    }

    private static void Bodies(float[] ground, int width, int height, float level, float[] levels, int[] body, List<Body> bodies, Stack<int> work)
    {
        bodies.Clear();
        System.Array.Clear(body, 0, width * height);

        for (int start = 0; start < width * height; start++)
        {
            if (body[start] != 0 || !(ground[start] < (levels != null ? levels[start] : level)))
            {
                continue;
            }

            Body found = new Body { Deepest = -1f };
            int number = bodies.Count + 1;

            body[start] = number;
            work.Push(start);

            while (work.Count > 0)
            {
                int at = work.Pop();
                int x = at % width;
                int y = at / width;
                float deep = (levels != null ? levels[at] : level) - ground[at];

                found.Cells++;

                if (deep > found.Deepest)
                {
                    found.Deepest = deep;
                    found.DeepX = x;
                    found.DeepY = y;
                }

                found.Open |= x == 0 || y == 0 || x == width - 1 || y == height - 1;

                for (int side = 0; side < 4; side++)
                {
                    int nx = x + (side == 0 ? 1 : side == 1 ? -1 : 0);
                    int ny = y + (side == 2 ? 1 : side == 3 ? -1 : 0);

                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                    {
                        continue;
                    }

                    int next = ny * width + nx;

                    if (float.IsNaN(ground[next]))
                    {
                        found.Open = true;
                    }
                    else if (body[next] == 0 && ground[next] < (levels != null ? levels[next] : level))
                    {
                        body[next] = number;
                        work.Push(next);
                    }
                }
            }

            bodies.Add(found);
        }
    }
}
