namespace ClaudeCodeUI.Models;

public class ModifiedFile
{
    public string FullPath  { get; set; } = "";
    public string FileName  { get; set; } = "";   // 확장자 제외
    public string Extension { get; set; } = "";   // 확장자만 (.cs 등)
    public string Operation { get; set; } = "";   // Write / Edit / Read / Bash

    public string OperationColor => Operation switch
    {
        "Write"  => "#3FB950",
        "Edit"   => "#F0A500",
        "Read"   => "#8B949E",
        _        => "#555555"
    };
}
