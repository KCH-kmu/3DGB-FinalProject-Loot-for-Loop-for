타이틀 화면

시작 씬: Assets/Scenes/Title.unity (Build Settings의 첫 번째 씬)
새로하기: Hideout_Bunker 씬 진입
이어하기: 현재 프로젝트에 디스크 저장/불러오기가 없어 비활성화
환경설정: 전체 음량, 전체 화면; 설정은 PlayerPrefs에 저장
종료: 빌드에서는 앱 종료, Unity Editor에서는 Play 모드 종료

로컬라이제이션
Unity Localization 1.5.14의 String Table Collection: Title UI
위치: Assets/Localization/Title UI
Locale: en, ko, fr. 첫 실행 기본값: 한국어.
Window > Asset Management > Localization Tables에서 Title UI 컬렉션을 선택하여 문구 수정.
각 Text에 Localize String Event가 연결되어 있으며 국기 버튼은 전역 SelectedLocale을 변경한다.
선택 언어는 Game.SelectedLocale 키로 저장된다.
TitleUI.csv는 최초 테이블 생성용 초기 문구다. 생성 후에는 String Table을 원본으로 사용한다.
씬 재생성은 번역자가 수정한 기존 테이블 문구를 덮어쓰지 않는다.
현재 번역 범위는 타이틀 및 타이틀 환경설정 UI이며, 기존 인게임 UI는 별도 연결이 필요하다.

배경 / 편집
Game 씬의 환경을 별도 Title 씬으로 복사했다. 원본 Game 씬은 변경하지 않는다.
플레이어와 게임 진행 로직은 타이틀에서 실행되지 않는다.
Title Screen 아래 네 개의 viewpoint Transform 위치/회전으로 카메라 구도를 수정한다.
secondsPerView: 구도별 재생 시간. 기본 12초, 순환 시 어두워지는 전환.
Assets/TitleScreen/Backdrop.mat의 Blur로 배경 흐림 강도를 조절한다.
메뉴 및 국기 버튼은 Canvas 아래 실제 UI 오브젝트이므로 씬에서 편집 가능하다.
Tools > Title Screen > Create Title Scene은 현재 Game 환경을 다시 복사하여 Title 씬의 배치 변경을 덮어쓴다.

검증
TitleScreenValidation.Run: Unity batch Play 검사 및 ../.utmp/TitleQA 캡처 생성.
검사 항목: 배경 렌더링, 카메라 이동/순환, 3개 Locale의 실제 문구, 포인터 레이캐스트,
Input System UI 액션, 환경설정 열기/닫기와 음량, 저장 미구현 상태, 새 게임 은신처 진입.
