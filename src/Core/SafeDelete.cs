using System;
using System.IO;

namespace CmccEdu
{
    internal static class SafeDelete
    {
        public static void File(string path, string tag = "DEL")
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
            catch (Exception ex)
            {
                AppLog.Write("删除文件失败 " + path + ": " + ex.Message, tag);
            }
        }

        public static void Try(Action action, string what, string tag = "SYS")
        {
            if (action == null) return;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                AppLog.Write(what + "失败: " + ex.Message, tag);
            }
        }
    }
}
