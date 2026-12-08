import { cruise, type ICruiseResult } from "dependency-cruiser";
import extractDepcruiseOptions from "dependency-cruiser/config-utl/extract-depcruise-options";
import { expect, it } from "vitest";

// ルール7・12・14の機械的なチェック（依存の向き）。
// ルールの中身は .dependency-cruiser.cjs にある。`npm test` だけで依存の向きの違反にも気づけるようにする。

it("依存の向きのルールに違反していない", async () => {
  const options = await extractDepcruiseOptions("./.dependency-cruiser.cjs");
  const { output } = await cruise(["src"], { ...options, validate: true, outputType: "json" });
  const result: ICruiseResult = typeof output === "string" ? JSON.parse(output) : output;

  const violations = result.summary.violations.map(
    (violation) => `${violation.rule.name}: ${violation.from} → ${violation.to}`,
  );
  expect(violations).toEqual([]);
  expect(result.summary.totalCruised).toBeGreaterThan(0);
});
