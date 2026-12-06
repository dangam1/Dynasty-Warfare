# 아키텍처 초안

## 핵심 설계 원칙

- 바닐라 게임 객체를 직접 저장소로 삼지 않고, 모드 고유 데이터와 바닐라 객체 참조를 분리한다.
- 개체/왕국/마을/군대의 런타임 식별자는 게임 DLL 분석 뒤 안정적인 식별 전략을 정한다. Unity 인스턴스 ID를 세이브 간 영속 ID로 간주하지 않는다.
- 저장 데이터에는 `schemaVersion`을 넣고, 로드 시 단계별 마이그레이션을 지원한다.
- 게임 이벤트 패치(Harmony 등)는 가능한 한 작고 원복 가능하게 유지한다.
- UI, 데이터 모델, 게임 패치, 밸런스 데이터는 서로 분리한다.

## 기능 모듈

1. Dynasty: 클랜 멤버십, 혈통, 본가/방계, 왕위 후계자, 마을 지도자 후계자
2. Traits: 개체/가문/군대 특성, 0~12성 스탯 곡선, 수치 툴팁
3. Naming: 국가/가문/인물 이름 생성기와 사용자 편집 목록
4. Lists: 국가·가문·군대·언어·즐겨찾기 뷰와 검색/필터
5. Warfare: 목표 명령, 지휘관 평가, 정찰/축차투입/포위/방어/후퇴
6. Military: 표준 장비 프리셋, 부대 분할, 팀별 임무

## 데이터 경계

- `Data/Names`: 한국 판타지 작명 풀
- `Data/Traits`: 밸런스 곡선 초안
- `Data/Warfare`: 전략 설명 및 능력치 조건 초안
- `Code/Core`: 모듈 수명주기와 공통 서비스
- `Code/Modules`: 기능별 구현

JSON 초안은 현재 런타임에 연결되어 있지 않으며, 게임 버전의 실제 API를 확인한 뒤 로더와 검증기를 구현한다.


## v0.4.0 마을 지도자 모듈 연결

- 도시 목록: `MapBox.cities` -> cached `List<object>`
- 현 지도자: `City.leader`
- 지도자 변경: `City.setLeader(Actor, true)` (기존 지도자는 `removeLeader()`로 먼저 해임)
- 후계자 저장: `CityData`의 custom long key `dynasty_warfare_v1_city_successor_id`
- 사망 계승: `City.removeLeader()` Postfix -> 유효성 검사 -> `City.setLeader(successor, true)`
- 후보 조건: 동일 마을 주민, 동일 왕국, 생존·지성체(미성년자 포함), 현재 왕/현 지도자 제외. 클랜 소속 조건은 두지 않습니다.
- UI: F8의 `마을 지도자 관리` 탭. 후보 검색과 페이지 이동은 캐시된 ActorRow를 사용합니다.

## v0.4.0 마을 지도자 모듈

- 마을 목록: `MapBox.cities`를 `DynastyReflection.GetCities()`에서 읽고 F8 창의 월드 캐시에 보관합니다.
- 지도자 조회: `City.leader`.
- 지도자 임명: 기존 지도자가 있으면 `City.removeLeader()`, 새 지도자는 `City.setLeader(Actor, true)`로 설정합니다.
- 후계자 저장: `CityData`의 사용자 정의 long 키 `dynasty_warfare_v1_city_successor_id`.
- 지도자 사망 계승: `City.removeLeader()` Prefix에서 사망한 기존 지도자와 지정 후계자 ID를 보관하고, Postfix에서 마을/왕국 거주 조건을 재검증한 뒤 `City.setLeader(successor, true)`를 호출합니다.
- 후보 조건: 해당 마을 주민, 해당 왕국 소속, 생존·지성체(미성년자 포함), 현재 왕과 현 지도자는 제외. 클랜 종류는 제한하지 않습니다.
- 성능: 후보 행은 마을 변경/전체 새로고침/후보 지정 직후에만 다시 만들며 OnGUI는 캐시를 렌더링합니다.


## v0.5.0 방계 가문 데이터

- 생성 API: `World.world.clans.newClan(Actor, bool)`가 반환하는 새 `Clan` 객체를 사용합니다.
- 본가/방계 관계는 새 Clan의 `ClanData` custom long 영역에 모드 키로 저장합니다.
- `parent_id`는 바로 위 가문, `root_id`는 최상위 본가, `founder_id`는 해당 방계의 창설자를 나타냅니다.
- 계보는 ID 참조로 연결하므로 게임 객체 자체를 별도 직렬화하지 않습니다.
- 새 분가에 편입할 추가 구성원은 기존 `Actor.setClan(Clan)` 경로를 사용합니다.


## 가문 후계자 지정 (v0.5.2)
- 수동 지정 후계자 ID는 `ClanData`의 custom long key `dynasty_warfare_v1_clan_designated_heir_id`에 저장합니다.
- 후계자는 해당 가문의 생존한 지성체 구성원이어야 하며, 미성년자도 허용합니다.
- `Clan.getNextChief()`가 인자 없이 `Actor`를 반환하는 시그니처인지 런타임에서 확인한 뒤 Harmony Postfix를 설치합니다. 훅이 설치되면 바닐라가 다음 가문장을 조회할 때 유효한 수동 지정 후계자를 반환합니다.
- 메서드 시그니처가 다른 게임 빌드에서는 자동 승계 훅을 설치하지 않고, 수동 지정 UI/저장 기능만 유지합니다.
