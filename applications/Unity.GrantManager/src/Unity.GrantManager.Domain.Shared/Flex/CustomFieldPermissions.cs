using Unity.Modules.Shared;

namespace Unity.GrantManager.Flex
{
    public static class CustomFieldPermissions
    {
        /// <summary>
        /// Returns the permission needed to edit custom field values shown under the given UI anchor:
        /// fields in their own custom tab use the solitary-tab permission, fields placed inside a
        /// built-in tab (Applicant Info, Project Info, etc.) use the existing-tab permission.
        /// </summary>
        public static string GetUpdatePermission(string? uiAnchor)
        {
            return uiAnchor == FlexConsts.CustomTab
                ? UnitySelector.Custom.SolitaryTab.Update
                : UnitySelector.Custom.ExistingTab.Update;
        }
    }
}
