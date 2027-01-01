export interface PayrollProblem { readonly name: string; readonly message: string; readonly employeeId: string }

export class PayrollError extends Error {
  readonly employeeId: string;

  constructor(employeeId: string, message: string) {
    super(message);
    this.name = "PayrollError";
    this.employeeId = employeeId;
  }
}

export class ValidationError extends PayrollError {
  readonly field: string;
  readonly value: number;

  constructor(employeeId: string, field: string, value: number) {
    super(employeeId, `${field} cannot be negative`);
    this.name = "ValidationError";
    this.field = field;
    this.value = value;
  }
}

export class UnknownDeductionError extends PayrollError {
  readonly code: string;

  constructor(employeeId: string, code: string) {
    super(employeeId, `no deduction is defined with the code ${code}`);
    this.name = "UnknownDeductionError";
    this.code = code;
  }
}
