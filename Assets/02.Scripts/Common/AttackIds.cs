namespace BoneBreaker
{
    /// <summary>AttackId와 CastId 모두 여기서 받는다.</summary>
    public static class AttackIds
    {
        private static int _next;

        public static int Next() => ++_next;

        public static void Reset() => _next = 0;
    }
}
