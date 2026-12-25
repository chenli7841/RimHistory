# HCE-003 配置示例

本文件是配置参考，不会作为 Def 加载。当前 Mod 不包含原创音频文件。

## SoundDef 与 OGG

把音频文件放到 Mod 的 `Sounds/Historical/Effects/WarDrumSlow.ogg`，并在实际 Def 文件中定义：

```xml
<SoundDef>
  <defName>HR_HCE_WarDrumSlow</defName>
  <context>MapOnly</context>
  <maxSimultaneous>1</maxSimultaneous>
  <subSounds>
    <li>
      <grains>
        <li Class="AudioGrain_Clip">
          <clipPath>Historical/Effects/WarDrumSlow</clipPath>
        </li>
      </grains>
      <volumeRange>40~40</volumeRange>
      <distRange>10~80</distRange>
    </li>
  </subSounds>
</SoundDef>
```

`clipPath` 使用 `Sounds/` 下的相对路径，不写扩展名。可以先在 Dev Mode 运行 HCE 的测试音效入口验证已有 SoundDef。

## SongDef 与 OGG

把音乐文件放到 `Sounds/Historical/Music/SolemnPrologue.ogg`：

```xml
<SongDef>
  <defName>HR_HCE_SolemnPrologue</defName>
  <playOnMap>true</playOnMap>
  <clipPath>Songs/Historical/SolemnPrologue</clipPath>
  <volume>0.9</volume>
</SongDef>
```

## HCE 阶段

```xml
<li>
  <stageId>title-intro</stageId>
  <type>ShowTitle</type>
  <title>骊山之变</title>
  <subtitle>西周王朝的终章</subtitle>
  <dateText>公元前771年</dateText>
  <locationText>骊山 · 周王畿</locationText>
  <durationSeconds>6</durationSeconds>
  <fadeInSeconds>1</fadeInSeconds>
  <fadeOutSeconds>1</fadeOutSeconds>
  <letterboxEnabled>true</letterboxEnabled>
</li>
<li>
  <stageId>focus-royal-leader</stageId>
  <type>CameraFocus</type>
  <actorId>RoyalLeader</actorId>
  <zoomPreset>Close</zoomPreset>
  <transitionSeconds>1.2</transitionSeconds>
  <waitForCompletion>true</waitForCompletion>
</li>
<li>
  <stageId>play-war-drum</stageId>
  <type>PlaySound</type>
  <soundDef>HR_HCE_WarDrumSlow</soundDef>
  <playMode>MapPosition</playMode>
  <targetMarker>CoalitionAssemblyArea</targetMarker>
</li>
<li>
  <stageId>music-prologue</stageId>
  <type>PlayMusic</type>
  <musicId>HR_HCE_SolemnPrologue</musicId>
  <fadeInSeconds>2</fadeInSeconds>
  <volumeMultiplier>0.7</volumeMultiplier>
  <loop>true</loop>
</li>
<li>
  <stageId>stop-prologue</stageId>
  <type>StopMusic</type>
  <fadeOutSeconds>2</fadeOutSeconds>
</li>
<li>
  <stageId>return-camera-control</stageId>
  <type>CameraRelease</type>
</li>
```

For a dialogue stage, `autoFocusSpeaker`, `speakerZoomPreset`, and `cameraTransitionSeconds` are optional. The current Lishan pre-battle dialogue enables speaker focus.
