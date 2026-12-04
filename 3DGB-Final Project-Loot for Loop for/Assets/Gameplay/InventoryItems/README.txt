아이템 등록 및 저장 구조 (2026-12-04)

등록 현황
- 기존 정의 20종(InventoryItems 19종 + Resources/StarterBackpack 1종).
- 신규 후보 75종 등록. 전체 ItemCatalog는 95종.
- 각 아이템은 하나의 .asset과 안정적인 .meta GUID를 가진다.
- itemId는 기존 ID를 보존하며, 카탈로그에서 중복을 검증한다.
- 하나의 아이콘은 하나의 아이템에만 배정한다.
- 기존 아이콘 없는 갑옷/가방 3종/식수는 기존 문자 표시를 유지한다.
- 외부 의료 팩의 16종 중 10개 사용, 6개 예비.
- Resources/ItemCatalog.asset은 모든 아이템을 참조하므로 빌드에 포함된다.
- ItemCatalog.Load().Find(itemId)로 정의를 조회할 수 있다.

분류와 효과
- category는 제작 재료, 전자부품, 도구, 식량, 식재료, 약재, 생존용품,
  귀중품, 수집품, 판매품, 의료용품, 장비, 탄약을 구분한다.
- 신규 식량: 허기 15 회복. 오렌지/코코넛은 수분 10도 회복.
- 거즈 10, 응급처치 키트 30, 메디킷 70, 개인 구급낭 45 체력 회복.
- 위 수치는 첫 연결을 위한 임시 밸런스 값이다.
- 지혈대, 부목, 모르핀, 아드레날린과 도구/생존용품은
  functionalityPending=true. 전용 기능 구현 전에는 사용 효과가 없다.
- 기존 식량과 의료용품의 ID 및 회복값은 보존한다.
- 제작/거래/임무 시스템 및 신규 드롭 배치는 이번 등록에 포함하지 않는다.
- 신규 표시 문자열은 GameplayUI.tsv와 Unity Localization 테이블에 기록한다.
  한국어/영어를 제공하고, 신규 프랑스어 칸은 영어 임시 문자열이다.

보유 내역 저장
- LootItemDefinition: 아이템 종류와 아이콘, 최대 중첩, 회복량, 장비 참조.
- LootStack: 정의 참조 + 수량 + 런타임 슬롯 번호 + 무기 런타임 상태.
- PlayerInventory.session: static PlayerInventoryState로 씬 간 유지.
- PlayerInventoryState: 가방, 주머니, 보안함, 장비를 메모리에서 관리.
- 플레이 세션 시작 시 ResetSession으로 초기화. 파일/DB 저장은 없다.
- 게임 종료 후 재실행하면 보유 아이템은 복원되지 않는다.
- 사망 시 가방/주머니/장비를 잃고 보안함 내용과 획득한 용량은 유지.
- LootContainer.startingContents는 씬의 초기 배치 데이터.
  실제 내용은 씬 오브젝트 메모리에 있어 씬을 재생성하면 초기화된다.
- PlayerPrefs는 타이틀 설정용이며 인벤토리 저장에 사용되지 않는다.

확장 시 권장
- 저장 파일은 itemId, 수량, 영역, 슬롯, 장비 ID, 장전 상태 등을 기록하고
  ItemCatalog에서 정의를 찾는 방식으로 추가한다. .asset 자체를 덮어쓰지 않는다.
- Tools/Gameplay/Inventory/Rebuild and Validate Item Catalog로
  카탈로그 갱신, ID/아이콘 중복, 누락 Sprite, 로컬라이징을 검증한다.
