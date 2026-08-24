# PROTOTYPE：基础战斗模拟

这个一次性原型回答一个问题：在不加入技能、羁绊和正式Boss机制时，已经确认的玩家底盘、敌人底盘与10关遭遇曲线，是否大致适合进入Unity实机测试？

它不是Unity战斗代码，也不会读取或修改任何CSV。模拟采用简化二维移动、即时弹道和近似站位，因此只能发现明显的数值偏差，不能代替实机结果。

运行全部10关，每关1000次：

```powershell
dotnet run --project Tools/PrototypeBattleSimulation -- --all --runs 1000 --seed 590
```

诊断用（只缩放模拟器中的敌人生命与伤害，不代表正式修改建议）：

```powershell
dotnet run --project Tools/PrototypeBattleSimulation -- --all --runs 1000 --seed 590 --enemy-scale 1.50
```

进入交互界面：

```powershell
dotnet run --project Tools/PrototypeBattleSimulation
```

第10关把0.75点Boss机制预算临时等效成约10%Boss生命，用于敏感性比较：

```powershell
dotnet run --project Tools/PrototypeBattleSimulation -- --all --runs 1000 --seed 590 --boss-reserve
```

原型回答完问题后应删除，结论保留在同目录的 `NOTES.md`。
