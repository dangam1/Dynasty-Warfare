# 바닐라 왕국 후계자 행 연결 분석 (v0.3.5)

업로드된 `Assembly-CSharp-Publicized.dll`의 메타데이터와 IL을 확인한 결과:

1. `KingdomWindow.showStatsRows()` 내부에서 `SuccessionTool.findNextHeir(Kingdom, Actor)`를 호출합니다.
2. 이 호출의 반환 `Actor`가 왕국 창의 `후계자` 통계 행을 구성하는 입력으로 전달됩니다.
3. `SuccessionTool.findNextHeir(Kingdom, Actor)`의 본문은 `getKingFromRoyalClan(Kingdom, Actor)`를 호출해 바닐라 계산값을 반환합니다.
4. 이전 버전은 `KingdomData` 사용자 정의 키를 읽어 모드 보조 패널만 갱신했습니다. 바닐라 `findNextHeir`의 반환값은 바꾸지 않았으므로 두 화면의 이름이 달랐습니다.
5. v0.3.5는 `SuccessionTool.findNextHeir`에 Harmony Postfix를 설치합니다. 수동 지정 후계자가 유효하면 반환 Actor를 교체합니다. 유효하지 않으면 기존 바닐라 결과를 보존합니다.

## 유효성 조건 (v0.4.3)
- 생존
- 나이 제한 없음(미성년자 포함)
- 지성체
- 현재 왕과 다른 개체
- 현재 왕족 가문 소속
- 다른 왕국에 소속되어 있지 않거나, 현재 왕국 소속

## 테스트 절차
1. F8 편집기에서 후계자를 지정합니다.
2. 왕국 창을 닫고 다시 엽니다.
3. 왕국 메인 정보의 바닐라 `후계자` 행을 확인합니다.
4. 로그에 설치 로그와 override 로그가 남는지 확인합니다.
5. 후계자를 해제한 뒤 왕국 창을 다시 열어 바닐라 자동 선택으로 돌아가는지 확인합니다.

실제 게임 내 컴파일과 실행 테스트는 이 개발 환경에서 수행하지 못했습니다. NML 런타임 컴파일과 위 테스트가 필요합니다.
