const int sensorPin = A0;
const int threshold = 50;               // 敲擊門檻（低於此值視為雜訊）
const unsigned long debounceDelay = 10; // 避免單次敲擊重複判定的冷卻時間 (ms)

unsigned long lastTapTime = 0;

void setup() {
  Serial.begin(115200); // 傳輸速率設定為 115200
}

void loop() {
  int sensorValue = analogRead(sensorPin);
  unsigned long currentTime = millis();
  if (currentTime - lastTapTime > debounceDelay && sensorValue > 20) {
    // 傳送格式："TAP:力道數值"
    Serial.print("TAP:");
    Serial.println(sensorValue);
    Serial.flush(); // 強制送出資料
    
    lastTapTime = currentTime;
  }
}