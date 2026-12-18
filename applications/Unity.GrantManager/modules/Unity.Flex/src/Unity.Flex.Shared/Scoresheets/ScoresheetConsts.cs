namespace Unity.Flex.Scoresheets
{
    public static class ScoresheetConsts
    {
        public const int MinTitleLength = 3;
        public const int MaxTitleLength = 60;

        // Names are derived from the title plus a "-v{version}" suffix (up to 12 chars for a uint
        // version), and AI-generated scoresheets use "ai-{formVersionId:N}-scoresheet" (46 chars).
        // Keep headroom above MaxTitleLength so a full-length title can still be cloned and versioned.
        public const int MaxNameLength = 80;
    }
}
