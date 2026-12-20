using System;
using System.Text.RegularExpressions;

namespace Shelf
{
    public static class Groups
    {
        public static readonly string[] Names = {
            "论文与课程", "创作与素材", "校园事务", "AI 与开发",
            "常用工具", "游戏娱乐", "个人资料", "待整理"
        };

        private static bool Has(string name, string pattern)
        {
            return Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // Classify by purpose first. A document or archive alone doesn't imply a topic.
        public static int Classify(string name, bool directory)
        {
            if (String.IsNullOrWhiteSpace(name)) return 7;
            string s = name.Trim();
            if (!directory && Has(s, @"\.(lnk|url)$"))
                s = s.Substring(0, s.Length - 4).TrimEnd();

            if (Has(s, @"简历|求职|岗位要求|证件|身份证|证明材料|报销|发票|合同|个人资料|个人档案|\brésumé\b|\bresume\b"))
                return 6;
            if (Has(s, @"班集体|班委|组织部|学生会|团组织|入团|共青团|入党|团员|团委|党支部|学生信息|综测|综合测评|志愿服务|奖学金"))
                return 2;
            if (Has(s, @"论文|课题|课程|作业|开题|答辩|研究|文献|教材|投稿|学术|教案|问卷|调研|Zotero|CiteSpace|\bSPSS\b|EndNote"))
                return 0;
            if (Has(s, @"崩坏|星穹铁道|绝区零|米哈游|原神|明日方舟|鹰角|女神异闻录|渔力全开|GalIsland|galgame|Plain Craft|Minecraft|PICO PARK|Stardew Valley|\bSteam\b|游戏|网易云音乐"))
                return 5;
            if (Has(s, @"前端|后端|源码|编程|开发|Claude|Codex|DeepSeek|Kimi Code|OpenCode|Visual Studio|VS Code|WorkBuddy|ChatGPT|Cursor|PyCharm|GitHub|Seedance|quickstart|-(main|master)$"))
                return 3;
            if (Has(s, @"素材|图片|表情|剪映|视频|摄影|录屏|海报|设计稿|剪辑|配音|Jianying|After Effects|Photoshop|Lightroom|Premiere|Illustrator|OBS Studio|DaVinci|Blender|Figma"))
                return 1;
            if (Has(s, @"飞书|微信|腾讯会议|远程|壁纸引擎|Wallpaper Engine|Download Manager|Microsoft Edge|Google Chrome|Firefox|Xmind|WPS Office|\bQQ\b|工具"))
                return 4;
            if (!directory && Has(s, @"\.(jpe?g|png|gif|webp|bmp|svg|tiff?|heic|avif|raw|psd|ai|aep|prproj|mp4|mov|avi|mkv|webm|wav|flac|mp3|m4a)$"))
                return 1;
            if (!directory && Has(s, @"\.(py|js|jsx|ts|tsx|cs|sln|cpp|java|ipynb|ps1|vue|go|rs)$"))
                return 3;
            if (!directory && Has(name.Trim(), @"\.(lnk|url|exe)$"))
                return 4;
            return 7;
        }
    }
}
