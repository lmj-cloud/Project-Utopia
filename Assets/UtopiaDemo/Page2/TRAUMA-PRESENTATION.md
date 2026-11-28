# Page2 총성 이후 1인칭 연출

## 1. 입장 카메라 분석

`Environment/FamilySpotting.playable`의 객석 샷은 3.96~8.24초(4.28초), 주인공 반응 샷은 7.96~10.24초(2.28초)다. 각각 진입 블렌드는 0.28초이며 샷 끝과 다음 샷 시작이 겹친다. 가족 발견 Timeline 전체 길이는 12.2초다. 대화 카메라 옵션의 기본값은 0.4초지만 현재 FamilySpotting의 dialogueCameraTrack이 미할당이므로 이 별도 블렌딩 경로는 사용하지 않는다. 대화 대기로 실제 재생 시간은 늘어날 수 있다. 이번 변경에서는 입장 카메라 시간을 수정하지 않았다.

## 2. 변경된 흐름

S06 `StarterShot` Signal(총성 직후) → `Page2S06Adapter` → `Page2TraumaPerspective.BeginImpact` → 카메라 기준점 잠금과 별도 Cinemachine override → 실제 머리 뼈를 따라가는 1인칭.

기존 전투의 체력 감소는 유지한다. 체력 0의 `Page2StoryController.PlayerDied`는 기존 패배 Timeline을 재생하고 `BeginFall`에 실제 쓰러짐 클립 길이(현재 약 4.04초)를 전달한다. 완전 암전 이후 시점 소유권을 반환한다. 본편 PlayerController와 공통 Direction 코드는 변경하지 않았다. `TryBeginStoryView`는 사용하지 않는다. 이 API의 IsStoryFirstPerson 상태가 기존 CanContinueOwnedCombat/스토리 피격을 거부해 S06 이후 멈추던 원인이었다. 시각적으로는 1인칭이지만 복싱 게임플레이의 시점 정책 상태는 그대로 유지한다.

## 3. 설정

- 이명 시작 음량 0.18 → 2.5초 동안 0.035로 감소.
- 이후 현재 체력/충격 당시 체력 비율에 따라 제곱 곡선으로 증가.
- 체력 0에서 0.22, 쓰러짐 모션 동안 SmoothStep으로 0까지 감소.
- 기존 TEMP_Ringing 클립 재사용. 최종 음원과 루프 접합부 청음은 미완료.
- 카메라 FOV 72도, Near Clip 0.025, 머리 기준 위 0.035m/앞 0.12m.
- 시야 가림 방지를 위해 소유 중 플레이어 Renderer의 forceRenderingOff를 임시 설정하고 반환 시 복구.
- S06 화면 오버레이/눈깜박임/기존 짧은 이명 Track, Glitch 화면 Track은 mute. 패배 후 씬 인계용 암전은 유지.
- 총성/접근음/전투/피해/기존 쓰러짐 애니메이션은 유지. 별도 카메라 흔들림·왜곡을 추가하지 않음.

## 4. 검증 (2026-11-25)

실제 Unity Play에서 S06 Begin과 Signal 순서 5단계 및 완료 1회 확인. 충격 뒤 실제 출력 카메라 `CM_Page2TraumaFirstPerson`, 카메라와 머리 거리 약 0.125m 확인. 현재 수정본은 게임플레이 IsStoryFirstPerson을 켜지 않고 출력 카메라만 1인칭으로 소유한다.

초기 이명 측정 0.1797 → 0.1592 → 0.0351. 기존 PlayerStatus.TakeDamage를 통한 테스트 피해로 체력 20%에서 0.1534, 체력 0에서 0.22, 쓰러짐 중간 0.1101, 끝 0 확인. 쓰러짐 검사 중 실제 557프레임 진행 및 기존 패배 애니메이션 시작 확인. S06 취소 및 연출 컴포넌트 비활성화 시 1인칭 해제/이명 0 확인. Time.timeScale=1 유지.

검사는 Play의 제어된 시작·피해 주입을 사용했다. 가족 발견부터 실제 AI 전투 전 과정의 수동 플레이, 구도·피격감·음량·음원 접합 품질은 별도 확인이 필요하다. 다른 구간 Page3/S07의 Play 종료 취소 오류 기록은 이번 수정 대상에 포함하지 않았다.

## 5. 실행과 재연결

Project에서 `Assets/Scenes/Page2.unity`를 열고 Play. 가족 발견과 링 입장을 거쳐 Kevin 체력 임계값(25%)에서 기존 총성 시퀀스가 실행된다. 자동 검사 피해는 저장되지 않았다.

연결을 다시 만들 경우 저장된 Page2를 편집 모드로 열고 `Utopia > Page2 > Apply first-person trauma presentation`을 실행한다. 이 도구는 Page2가 아니거나 미저장 변경이 있으면 거부하며, 기존 자식 오브젝트를 재사용한다. 평상시 테스트에는 다시 실행할 필요가 없다.

## 6. 총성 이후 멈춤 수정 및 실제 전투 연결 재검증

2026-11-25 사용자 재현 로그: `Page2 진행 중단: 입력 잠금과 스토리 피격 소유권이 일치하지 않습니다.` 기존 1인칭 정책 플래그가 복싱 피격을 차단하므로 Page2TraumaPerspective에서 해당 API 호출을 제거하고 AcquireTargetControl/ReleaseTargetControl과 Cinemachine 출력 override만 사용한다. 전환 시점은 BriefHallucination에서 StarterShot으로 앞당겼다.

실제 Unity Play에서 경기 시작 구간을 테스트용으로 준비하고 Kevin의 체력을 기존 API로 25% 임계값까지 낮췄다. 이후 플레이어에게 강제 피해를 주지 않고 기존 상대 AI/AnimationEvent의 실제 타격으로 진행했다. 대화는 기존 AdvanceDialogue API로 넘겼다. 입장부터의 물리 키 입력 수동 검증과는 구분한다.

재검증 결과 PASS: AI 피격 10회, TraumaSequence → GlitchStunned → PlayerDefeated → FadeToBlack → Completed → Page3/S07Playing. 3,333프레임 진행. 총성 이후 쓰러짐까지 100ms 간격 상태 검사에서 1인칭 출력 이탈 없음. 쓰러짐 중 출력 카메라 높이 3.3263 → 1.9337m, 이명 관측 최대 0.21975. 완전 암전 뒤 시점 소유권 반환 확인. Page3 MemoryStarted=true. 검사 구간 신규 런타임 오류 없음.

처음 연결 검사는 Pipeline의 RPC 시간 제한으로 결과 반환이 만료됐지만 실제 재생은 계속되어 Page3 진입을 별도로 확인했다. 두 번째 검사는 결과를 보관하는 일회성 외부 검사로 완료 값을 직접 회수했다. 프로젝트에는 검증용 런타임 부트스트랩이나 강제 피해 코드를 추가하지 않았다.
## 7. 네 번 피격과 의식 소실 (현재 설정, 2026-11-25)

이 절이 앞선 이명 감쇠 설정을 대체한다. 1인칭 진입 시 실제 체력을 최대값 100으로 맞춘다. 유효한 기존 AI AttackReceived 이벤트마다 기존 피해를 포함한 최종 체력을 75/50/25/0으로 정규화한다. 회피·거부된 공격은 세지 않는다. PlayerStatus/PlayerMeleeCombat/SparringOpponent 소스와 전역 피해 설정은 변경하지 않았다. 현재 Page2 AI 기본 타격 10 기준으로 네 번 피격을 실제 검증했다.

이명은 0.12에서 시작해 시간과 체력 감소에 따라 단조 증가하여 사망 시 0.75에 도달하며, 쓰러짐 이후 5.75초 동안 감소한다. 조절 필드는 Page2Story의 Page2TraumaPerspective이다.

쓰러짐 시작 후 0.8초에 걸쳐 천장을 향한다. 머리 뼈에 따른 실제 카메라 높이 하강은 유지한다. 눈꺼풀은 상하 두 검은 uGUI Image가 화면 중앙으로 닫히는 방식이다.

- 첫 깜빡임: 0.8~1.15초 닫힘, 1.3~1.8초 열림.
- 두 번째: 2.0~2.45초 닫힘, 2.65~3.3초 열림.
- 최종 눈 감김: 3.7~4.7초 완전 암전, 이후 기존 Timeline 암전과 Page3 인계까지 유지.
- 첫 재개방에서 Gaussian DoF 반경 0.7, 두 번째 1.5. 전용 Volume의 런타임 프로필을 사용하고 원본 공유 재질/프로필은 변경하지 않는다.
- 두 번의 깜빡임은 닫힘 2회·열림 2회이며 마지막 영구 눈 감김까지 포함하면 닫힘은 총 3회다.

실제 Play AI 연속 검증 PASS: 타격 4회, HP [75,50,25,0], 좌상단 체력바 fill [0.75,0.5,0.25,0], 닫힘 3회/열림 2회, 두 단계 흐림, 천장 정면, 최종 가림, 이명 증가 중 감소 없음, 정점 0.7499, 총성 이후 시점 이탈 없음, 완전 암전 뒤 시점 반환, Page3/S07 시작. 2,505프레임 진행. ScreenCaptureAsTexture로 실제 Game 화면의 첫 재개방·두 번째 재개방·최종 암전을 캡처하여 확인했다.

새 구성: ConsciousnessCanvas/UpperEyelid/LowerEyelid, ConsciousnessBlur, Page2ConsciousnessFade.cs, Page2ConsciousnessProfile.asset. 기존 Page3 useSofaPresentation=true 및 SilverMedal_Page3를 재사용하며 Page3 씬을 수정하지 않는다.
추가 검증: 기존 Page3 집 소파에서 은메달을 든 실제 Game 화면을 확인했다. 흐림 1단계/눈꺼풀 Closure 0.63485에서 중단한 뒤 Closure 0, BlurStage 0, 이명 0, 이전 카메라 CM_Family_Arena 복귀 검사 PASS. 검증용 체력과 오브젝트 상태는 Play 종료로 폐기했다.

## 8. 신호탄과 전장 환청 믹스 (2026-11-25)

Pro Sound Collection의 현실 계열 후보 937개를 파일명·폴더·RIFF/WAVE 헤더로 조사했다. 총기 99, 탄환 263, 폭발/화재 40, 무전/잡음 28, 금속/파편 105, 사람 반응 396, 배경 6. 모두 실제 WAV이며 LFS 복원·다운로드는 수행하지 않았다. 전수 청음 판정은 아니다.

24개 원본 WAV를 조합하여 Audio/S06_OutdoorStarter.wav(3초)와 Audio/S06_SubjectiveBattlefieldLoop.wav(24초 스테레오)를 생성했다. 정확한 참조 목록은 Audio/SOUND-SOURCES.txt에 있다. 전용 육상 출발 신호탄 녹음은 확인하지 못했으며 리볼버 단발을 신호탄 후보로 사용한다. 장면의 실제 사건은 육상 경기 출발 신호이며 이후 총격·폭발은 주인공의 주관적 환청이다.

큰 단발은 Starter Audio Track에 3초짜리 잔향 길이로 연결했다. 기존 합성 Approach Audio Track은 mute. 반복 이명 AudioSource에는 전장 믹스를 연결하여 기존 음량 상승·쓰러짐 감쇠·취소 정리 경로를 그대로 사용한다. 기존 추가 총격 음원은 실제 pistol_shot_02로 교체하고 0.12로 낮췄다. 원본 외부 WAV와 메타는 수정하지 않았다.

믹스는 소총/권총/기관총 연사, 좌우 탄환 통과음, 원거리 폭발과 낮은 폭음, 무전 정전기, 금속 충격, 작은 사람 반응/호흡, 화재음을 시간차로 겹친다. 이명 성분은 낮은 1100Hz 잔류 톤으로만 남는다. 파일 피크 0.90, 스테레오/44.1kHz/16bit PCM. 별도 사운드 파일로 구워 재생하므로 런타임 AudioSource를 계속 생성하지 않는다.

기존 Inspector Impact Gain/Collapse Peak Gain은 이제 전체 주관적 전장 믹스의 시작/최대 음량이다. 신호탄 자체 음량은 S06 > 오디오 Starter AudioSource의 Volume(초기 연결 0.9)과 Timeline Audio 설정에서 조절한다. 도구 Utopia > Page2 > Build and connect trauma sound mix는 현재 미저장 내용까지 저장하므로 실행 전 변경을 확인한다. 이번 작업의 기존 미저장 내용 동시 저장은 사용자 승인을 받았고 Temp/restore에 현재 씬 복사본도 남겼다.

새 사운드 연속 Play 검증 PASS: S06_SubjectiveBattlefieldLoop 실제 재생 true, 길이 24초/2채널, AI 피격 4회와 HP/HUD 단계 유지, 눈꺼풀 두 번 재개방·두 단계 흐림·완전 암전·Page3 MemoryStarted 확인. 2,497프레임 진행. 이번에 사용자가 조절한 최대 Gain=1을 그대로 보존했으며 관측 음량 최대 약 0.9998이었다. 정확한 청감 밸런스와 헤드폰별 적합성은 사용자 수동 검토 대상이다.

## 9. 피격 슬로모션과 느린 눈 감김 (현재 설정)

유효 피격마다 0.85초(실시간)의 감속 펄스를 실행한다. 초반 10% 진입, 50% 유지, 마지막 40% 회복. 게임 시간 배율 0.25, 사운드 pitch 0.5. 첫 세 타격은 매번 원래 속도로 복귀하며 네 번째는 쓰러짐 감속으로 연결한다. Time.timeScale/fixedDeltaTime과 연결된 AudioSource들의 원래 pitch를 보관하며 완료/취소/비활성화 때 복원한다. 별도 오디오 파일의 PCM은 변경하지 않는다.

쓰러짐 Animation Timeline clip timeScale=0.45, 길이 약 8.98초. Director는 UnscaledGameTime으로 유지하여 전체 Time.timeScale을 낮추어도 쓰러짐·인계 시계가 중복 감속되거나 멈추지 않는다. 주변 게임 시간은 쓰러짐 동안 0.45, 오디오는 pitch 0.55로 유지한다. Fade/종료 Timeline 길이는 14초, 최종 Fade 시작 13.16초다.

눈꺼풀 시간은 이전 설정의 2.8배다. 첫 감김 2.24~3.22초, 뜨기 3.64~5.04초(70%만 개방). 두 번째 감김 5.6~6.86초, 뜨기 7.42~9.24초(40%만 개방). 마지막 10.36~13.16초 동안 남은 시야가 서서히 잠기며 기존 검정 인계 화면으로 14초에 종료한다. 천장을 향하는 시선 이동은 1.8초다.

재검증 PASS: 실제 AI 4타격, 슬로 펄스 4회, 첫 세 펄스 정상속도 복귀 3회, 최소 TimeScale 0.25/pitch 0.5, HP/HUD 75/50/25/0 유지. 두 번 재개방/마지막 영구 감김, 두 단계 흐림, 천장 시점, 전장 믹스 재생, 1인칭 유지, Page3/S07 시작 통과. 3,554프레임 진행. 다음 씬의 TimeScale=1, fixedDeltaTime 약 0.02 복원 확인.

속도 재연결 메뉴: Utopia > Page2 > Apply slow impact and eyelid timing. 쓰러짐 모션 속도는 Timeline Boxing Defeat clip의 Speed, 전체 게임 감속은 Page2TraumaPerspective의 Fall Time Scale이다. 두 값은 별개다. 새로운 외부 음원 생성이나 PlayerController/전투 코드 수정은 없다.

중단 복구 검사 PASS: 감속 중 TimeScale 0.25/pitch 0.5에서 컴포넌트를 비활성화한 뒤 TimeScale 1/pitch 1/fixedDeltaTime 약 0.02 복원. 최종 Page2 편집 모드이며 신규 컴파일 오류 없음.
