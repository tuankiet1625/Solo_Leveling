# Story 008: Game shell + presentation (menu, cài đặt, tạm dừng, âm thanh, đồ họa, animation, VFX)

> **Epic**: micro-arena-survivor
> **Status**: Implemented — chờ kiểm tra trong Editor (chưa biên dịch / chưa chạy trong Unity)
> **Layer**: Presentation
> **Type**: Visual/Feel + UI + Audio
> **Estimate**: L
> **Manifest Version**: N/A (minimal — no control manifest)
> **Last Updated**: 2026-11-12

## Context

Bảng trạng thái sau story 007 còn thiếu: đồ họa (mọi thứ là khối màu), animation và VFX đẹp, âm thanh,
menu chính / cài đặt / tạm dừng. Story này bổ sung toàn bộ phần đó **mà không đổi luật chơi**: mọi chỉ số,
va chạm, thời gian combo, wave, thẻ vẫn như cũ.

Ràng buộc: dự án không có file art hay audio nào được import. Vì vậy toàn bộ model, texture, âm thanh và nhạc đều
được **tạo bằng code lúc chạy** (procedural): không cần tải asset, không có license bên thứ ba.

---

## Đã làm

### Menu chính, tạm dừng, cài đặt, hướng dẫn — `Assets/Scripts/UI/GameMenus.cs`
- **Menu chính** khi mở game (game tạm dừng phía sau qua `GamePause`): Bắt đầu / Hướng dẫn / Cài đặt / Thoát.
- **Tạm dừng** bằng **Esc** hoặc **P** khi đang đánh (không mở chồng lên màn chọn thẻ hay màn thắng/thua):
  Tiếp tục / Chơi lại / Hướng dẫn / Cài đặt / Menu chính / Thoát game.
- **Cài đặt** (lưu bằng `PlayerPrefs`, `GameSettings.cs`): âm lượng tổng, nhạc nền, hiệu ứng âm thanh, cường độ rung
  màn hình (0–150%, 0 = tắt), bật/tắt số sát thương, toàn màn hình / cửa sổ, chất lượng đồ họa (Thấp = Mobile, Cao = PC),
  khôi phục mặc định.
- **Hướng dẫn**: điều khiển và mục tiêu.
- Màn thắng/thua có thêm nút **MENU CHÍNH** (phím **M**); Enter / R vẫn là chơi lại.
- Gợi ý "ESC Tạm dừng" ở góc trên phải khi đang đánh.
- Chạy với `-skipMainMenu` (hoặc bất kỳ tham số debug `-arena*` trong Development Build) sẽ bỏ qua menu chính,
  để các công cụ kiểm tra tự động vẫn chạy như cũ.

### Âm thanh — `Presentation/ProceduralAudio.cs`, `Presentation/AudioDirector.cs`
- 26 hiệu ứng tổng hợp: 3 tiếng vung kiếm, trúng đòn, chí mạng, quái chết, boss chết, nổ, lướt, bị đánh, Soul Burst,
  đạn phù thủy, cảnh báo vùng đỏ, đập đất, quái xuất hiện, boss gầm, tù và mở đợt, lật thẻ, thắng, thua, hồi sinh, âm UI.
- 3 vòng nhạc lặp liền mạch: **Menu** (ambient 70 bpm), **Chiến đấu** (124 bpm), **Boss** (140 bpm, Phrygian).
  Nhạc được render rải qua nhiều frame (≤ 4 ms/frame) nên không giật.
- Nhạc chuyển mượt (crossfade) theo trạng thái; bị "bóp" (low-pass) khi tạm dừng / chọn thẻ; tắt dần khi thắng/thua.
- Giới hạn tần suất từng âm (tránh dồn tiếng khi chém trúng nhiều quái), lệch cao độ nhẹ cho tự nhiên.

### Đồ họa — `Presentation/ArenaDressing.cs`, `Presentation/PresentationAssets.cs`
- Sàn đá lát (texture sinh bằng code) với rãnh phát sáng tím, vòng rune lớn xoay chậm ở tâm.
- Tường đá tối có viền phát sáng, 8 cột đá với chậu lửa (particle + đèn nhấp nháy) ở 4 góc và giữa 4 cạnh.
- Hư không bên ngoài: đá trôi nổi, tinh thể phát sáng, sương tím, bụi lửa lơ lửng.
- Hậu kỳ URP: Bloom, Vignette, ACES tonemapping, chỉnh màu.
- Quái và boss có model riêng ghép từ nhiều khối (`EnemyVisual.cs`): rệp 6 chân, phù thủy trùm mũ cầm cầu năng lượng,
  quái tự sát lõi dung nham bọc đá, Gargoyle có cánh, sừng và búa, Void Warden mặc giáp, vương miện, vầng hào quang,
  kiếm lớn và vòng rune dưới chân. Kaelen là kiếm sĩ giáp xanh có áo choàng, mũ trụ, kiếm phát sáng (`KaelenRig.cs`).
- Khối gameplay gốc (collider, kích thước, vị trí) **giữ nguyên**, chỉ ẩn renderer, nên va chạm và cân bằng không đổi.

### Animation — `KaelenRig.cs`, `EnemyVisual.cs` (procedural, không cần Animator)
- Kaelen: đi/chạy (vung chân tay, nhún, nghiêng theo hướng), 3 đòn combo khớp đúng thời điểm gây sát thương
  (`SwingDuration` × `SwingHitFraction`): chém ngang, chém chéo, đâm thẳng có lao người; vệt kiếm (trail) khi chém;
  lướt (chúi người + bóng mờ); Soul Burst (bật lên, dậm kiếm); bị đánh (giật lùi, chớp đỏ); bất tử sau hồi sinh
  (nhấp nháy); gục xuống khi hết máu; đứng dậy phát sáng vàng khi hồi sinh.
- Quái: nổi lên từ sàn khi xuất hiện, quay mặt về Kaelen, chớp trắng khi trúng đòn, chìm xuống khi chết; rệp bò chân,
  phù thủy lơ lửng và giật tay khi bắn, quái tự sát nảy và **phình to + nhấp nháy** khi sắp nổ.
- Boss: giơ vũ khí trong suốt thời gian vùng đỏ báo trước rồi đập xuống đúng lúc vùng đỏ kích hoạt;
  Void Warden đổi sang đỏ rực ở giai đoạn 2.

### VFX — `VfxDirector.cs`
- Tia lửa khi chém trúng (vàng + vòng sáng khi chí mạng), nổ mảnh theo màu loại quái khi chết, cổng triệu hồi khi quái
  xuất hiện, quả cầu lửa + khói + sóng xung kích khi quái tự sát nổ, bụi + vòng khi lướt, sóng tím + đèn chớp khi
  Soul Burst, bụi đá + vòng đỏ khi đòn boss đánh xuống, vụ nổ lớn khi boss chết, vệt sáng và đèn cho đạn phù thủy.
- Rung màn hình bổ sung (qua `ScreenShake.Kick`, theo cài đặt cường độ): Soul Burst, boss xuất hiện / chết / đập đất,
  Kaelen bị đánh.

### Chữ chiến đấu — `UI/CombatTextOverlay.cs`
- Số sát thương bay lên (mọi nguồn: chém, thẻ, Soul Burst, thiêu đốt); chí mạng màu vàng có dấu "!"; sát thương
  Kaelen nhận màu đỏ. Tắt được trong Cài đặt.
- Banner mở đợt: "ĐỢT 03/10 — Tiêu diệt 25 quái", "MINI-BOSS — Gargoyle Bạo Quân", "TRÙM CUỐI", banner "CUỒNG NỘ"
  khi Void Warden sang giai đoạn 2.
- Viền đỏ khi bị đánh, viền đỏ nhịp đập khi HP dưới 30%.

---

## Thay đổi ở code gameplay (chỉ thêm điểm móc, không đổi hành vi)

| File | Thay đổi |
|---|---|
| `WaveDirector.cs` | Thêm event `OnEnemySpawned`, `OnProjectileFired` |
| `AutoAttack.cs` | Thêm event `OnSwingStarted` (chuyển tiếp từ `ComboStateMachine`) |
| `PlayerController.cs` | Thêm getter `Config`, `IsMovementLocked` |
| `SoulBurst.cs` | Thêm getter `Config` |
| `ScreenShake.cs` | Thêm `IntensityScale` (cài đặt) và `Kick()`; mặc định 1 → hành vi cũ không đổi |
| `EndScreens.cs` | Thêm nút / phím M "MENU CHÍNH" (chỉ hiện khi có handler) |
| `UiKit.cs` | Thêm `CreateButton`, `CreateSlider` |
| `ArenaSceneBuilder.cs` | Thêm `GameShell` vào scene; tạo vật liệu giữ shader trong `Assets/Resources/PresentationShaderKeepers` |

## Cách lắp vào scene

- `GameShell` (composition root) được `ArenaSceneBuilder` thêm vào `Arena.unity`.
- Nếu scene **chưa build lại**, `GameShellBootstrap` tự cài `GameShell` khi scene load (tìm WaveDirector, Kaelen,
  EndScreens, ScreenShake, camera và lấy font từ HUD). Vì vậy chỉ cần mở `Arena.unity` và nhấn Play.
- `PresentationKeepersAutoCreate` (Editor) tự tạo các vật liệu giữ shader lần đầu mở project, để bản build player có đủ
  biến thể shader (Lit có emission, Particles/Unlit trong suốt).

## Cần kiểm tra trong Unity (chưa làm được ở môi trường viết code)

- [ ] Project biên dịch không lỗi (Console sạch) trên Unity 6000.6.3f1.
- [ ] Chơi trọn 10 wave: menu → chơi → tạm dừng → cài đặt → thắng/thua → menu chính.
- [ ] Bản build macOS: model, particle, hậu kỳ hiển thị đúng (không có vật liệu hồng).
- [ ] Hiệu năng: đợt 8–9 (nhiều quái nhất) vẫn giữ FPS mục tiêu.
- [ ] Chạy lại `tools/hud-feel-check` và `tools/soul-burst-check` để chắc chắn các rule cũ vẫn đạt.
- [ ] Ảnh chụp menu, tạm dừng, cài đặt, một wave đông quái, hai boss vào `production/qa/evidence/`.
