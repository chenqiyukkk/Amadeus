using System;
using System.Collections.Generic;
namespace Amadeus{
internal static class CompanionGesture{
 static readonly Dictionary<string,string[]> rows=new Dictionary<string,string[]>{
    {"wave",new[]{"问候","挥手","1800","手を振って"}},
    {"nod",new[]{"回应","点头","1250","うなずいて"}},
    {"wink",new[]{"回应","眨单眼","1150","ウインクして"}},
    {"raise_hand",new[]{"课堂","举手","1600","手を挙げて"}},
    {"explain",new[]{"课堂","摊掌讲解","2250","説明のポーズをして"}},
    {"ponder",new[]{"思考","托腮思考","2500","頬杖をついて"}},
    {"shake_head",new[]{"回应","摇头","1550","首を振って"}},
    {"shrug",new[]{"回应","耸肩","1800","肩をすくめて"}},
    {"hands_on_hips",new[]{"神态","叉腰","2200","腰に手を当てて"}},
    {"cheer",new[]{"鼓励","加油","1800","応援して"}},
    {"bow",new[]{"问候","鞠躬","2000","お辞儀して"}},
    {"salute",new[]{"问候","敬礼","1750","敬礼して"}},
    {"peace",new[]{"鼓励","比耶","1700","ピースして"}},
    {"thumbs_up",new[]{"鼓励","点赞","1650","親指を立てて"}},
    {"heart",new[]{"鼓励","双手比心","2250","両手でハートを作って"}},
    {"clap",new[]{"鼓励","鼓掌","2200","拍手して"}},
    {"high_five",new[]{"鼓励","击掌","1600","ハイタッチして"}},
    {"shush",new[]{"回应","嘘","1800","しーってして"}},
    {"facepalm",new[]{"神态","扶额","2000","額に手を当てて"}},
    {"cross_arms",new[]{"神态","抱臂","2250","腕を組んで"}},
    {"stretch",new[]{"日常","伸懒腰","2700","伸びをして"}},
    {"yawn",new[]{"日常","打哈欠","2650","あくびして"}},
    {"rub_eye",new[]{"日常","揉眼睛","2400","目をこすって"}},
    {"fix_hair",new[]{"日常","整理刘海","2100","前髪を直して"}},
    {"adjust_tie",new[]{"日常","整理领带","2000","ネクタイを直して"}},
    {"check_time",new[]{"日常","看手腕","2000","腕時計を見て"}},
    {"look_left",new[]{"观察","向左看","1800","左を見て"}},
    {"look_right",new[]{"观察","向右看","1800","右を見て"}},
    {"listen",new[]{"观察","侧耳倾听","2050","耳を澄まして"}},
    {"tilt_head",new[]{"观察","歪头","1700","首をかしげて"}},
    {"point_left",new[]{"指引","指左边","1900","左を指して"}},
    {"point_right",new[]{"指引","指右边","1900","右を指して"}},
    {"point_up",new[]{"指引","指上方","1700","上を指して"}},
    {"point_down",new[]{"指引","指下方","1700","下を指して"}},
    {"idea",new[]{"思考","灵光一闪","1800","ひらめいて"}},
    {"beckon",new[]{"指引","招手过来","2150","手招きして"}},
    {"stop_palm",new[]{"指引","示意停下","1600","ストップのポーズをして"}},
    {"present",new[]{"课堂","双手展示","2200","両手で紹介して"}},
    {"apologize",new[]{"问候","双手合十","2000","手を合わせて"}},
    {"surprised",new[]{"神态","吓一跳","1500","びっくりして"}},
    {"laugh",new[]{"神态","掩嘴笑","2200","口を押さえて笑って"}},
    {"blush",new[]{"神态","捂脸害羞","2350","照れて"}},
    {"sigh",new[]{"神态","叹气","2200","ため息をついて"}},
    {"victory",new[]{"鼓励","双臂欢呼","2100","万歳して"}},
    {"balance",new[]{"律动","张臂平衡","2450","両手を広げてバランスを取って"}},
    {"dance",new[]{"律动","轻快舞步","3600","踊って"}},
    {"welcome",new[]{"问候","欢迎","2200","歓迎して"}},
    {"farewell",new[]{"问候","挥手道别","2250","手を振って見送って"}},
 };
 internal static string Group(string id){return rows[id][0];}
 internal static string Label(string id){return rows[id][1];}
 internal static int Duration(string id){return int.Parse(rows[id][2]);}
 internal static string JapaneseCommand(string id){return rows[id][3];}
}}
