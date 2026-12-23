namespace CharacterPlanner.Simulation;

/// <summary>
/// Talents' stacks from hits and the enemies they mark (ADR 0071: Disruptor Rounds), for one fight, by row. Marks have no timer: they last
/// until the stacks are spent.
/// </summary>
internal sealed class MarkStackState(int rows)
{
    private readonly int[] stacks = new int[rows];
    private readonly HashSet<FightEnemy>[] marked = [.. Enumerable.Range(0, rows).Select(_ => new HashSet<FightEnemy>(ReferenceEqualityComparer.Instance))];
    private readonly List<FightEnemy>[] order = [.. Enumerable.Range(0, rows).Select(_ => new List<FightEnemy>())];

    /// <summary><paramref name="bullets"/> land on <paramref name="enemy"/>: each adds a stack, up to <paramref name="max"/>, and the enemy is marked.</summary>
    public void Hit(int row, FightEnemy enemy, int bullets, int max)
    {
        stacks[row] = Math.Min(max, stacks[row] + bullets);
        if (marked[row].Add(enemy)) { order[row].Add(enemy); }
    }

    public int Stacks(int row) => stacks[row];

    public bool Marked(int row, FightEnemy enemy) => marked[row].Contains(enemy);

    /// <summary>The row's stacks and marked enemies, in the order they were marked, cleared.</summary>
    public (int Stacks, FightEnemy[] Marked) Take(int row)
    {
        var taken = (stacks[row], order[row].ToArray());
        stacks[row] = 0;
        marked[row].Clear();
        order[row].Clear();
        return taken;
    }
}
