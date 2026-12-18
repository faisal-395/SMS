using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolMS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218092327_AddFees : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "fee_heads",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                frequency = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                months = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                sibling_discount = table.Column<bool>(type: "boolean", nullable: false),
                display_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fee_heads", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "fee_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                due_day = table.Column<int>(type: "integer", nullable: false),
                late_fine_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                late_fine_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                late_fine_cap = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                bank_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                account_title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                account_no = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                voucher_note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                sibling_rule_enabled = table.Column<bool>(type: "boolean", nullable: false),
                second_child_percent = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                third_child_percent = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                family_vouchers = table.Column<bool>(type: "boolean", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fee_settings", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "fee_vouchers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                voucher_no = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                section_id = table.Column<Guid>(type: "uuid", nullable: false),
                month = table.Column<DateOnly>(type: "date", nullable: false),
                issue_date = table.Column<DateOnly>(type: "date", nullable: false),
                due_date = table.Column<DateOnly>(type: "date", nullable: false),
                arrears = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fee_vouchers", x => x.id);
                table.ForeignKey(
                    name: "fk_fee_vouchers_academic_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "academic_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fee_vouchers_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fee_vouchers_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "payments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                receipt_no = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: true),
                date = table.Column<DateOnly>(type: "date", nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                remarks = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                is_reversed = table.Column<bool>(type: "boolean", nullable: false),
                reversed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                reversed_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                reversal_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payments", x => x.id);
                table.ForeignKey(
                    name: "fk_payments_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "concessions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                fee_head_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                value = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_concessions", x => x.id);
                table.ForeignKey(
                    name: "fk_concessions_fee_heads_fee_head_id",
                    column: x => x.fee_head_id,
                    principalTable: "fee_heads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_concessions_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "fee_structures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                class_id = table.Column<Guid>(type: "uuid", nullable: false),
                fee_head_id = table.Column<Guid>(type: "uuid", nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fee_structures", x => x.id);
                table.ForeignKey(
                    name: "fk_fee_structures_academic_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "academic_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fee_structures_classes_class_id",
                    column: x => x.class_id,
                    principalTable: "classes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fee_structures_fee_heads_fee_head_id",
                    column: x => x.fee_head_id,
                    principalTable: "fee_heads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "student_charges",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                student_id = table.Column<Guid>(type: "uuid", nullable: false),
                fee_head_id = table.Column<Guid>(type: "uuid", nullable: true),
                description = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                month = table.Column<DateOnly>(type: "date", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_student_charges", x => x.id);
                table.ForeignKey(
                    name: "fk_student_charges_fee_heads_fee_head_id",
                    column: x => x.fee_head_id,
                    principalTable: "fee_heads",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_student_charges_students_student_id",
                    column: x => x.student_id,
                    principalTable: "students",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "fee_voucher_lines",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                voucher_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                fee_head_id = table.Column<Guid>(type: "uuid", nullable: true),
                charge_id = table.Column<Guid>(type: "uuid", nullable: true),
                description = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                discount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                net = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fee_voucher_lines", x => x.id);
                table.ForeignKey(
                    name: "fk_fee_voucher_lines_fee_heads_fee_head_id",
                    column: x => x.fee_head_id,
                    principalTable: "fee_heads",
                    principalColumn: "id");
                table.ForeignKey(
                    name: "fk_fee_voucher_lines_fee_vouchers_voucher_id",
                    column: x => x.voucher_id,
                    principalTable: "fee_vouchers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "payment_allocations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                voucher_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                school_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                updated_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payment_allocations", x => x.id);
                table.ForeignKey(
                    name: "fk_payment_allocations_fee_voucher_lines_voucher_line_id",
                    column: x => x.voucher_line_id,
                    principalTable: "fee_voucher_lines",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_payment_allocations_payments_payment_id",
                    column: x => x.payment_id,
                    principalTable: "payments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_concessions_fee_head_id",
            table: "concessions",
            column: "fee_head_id");

        migrationBuilder.CreateIndex(
            name: "ix_concessions_school_id",
            table: "concessions",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_concessions_student_id",
            table: "concessions",
            column: "student_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_heads_school_id",
            table: "fee_heads",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_heads_school_id_name",
            table: "fee_heads",
            columns: new[] { "school_id", "name" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_fee_settings_school_id",
            table: "fee_settings",
            column: "school_id",
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_fee_structures_class_id",
            table: "fee_structures",
            column: "class_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_structures_fee_head_id",
            table: "fee_structures",
            column: "fee_head_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_structures_school_id",
            table: "fee_structures",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_structures_session_id_class_id_fee_head_id",
            table: "fee_structures",
            columns: new[] { "session_id", "class_id", "fee_head_id" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_fee_voucher_lines_fee_head_id",
            table: "fee_voucher_lines",
            column: "fee_head_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_voucher_lines_school_id",
            table: "fee_voucher_lines",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_voucher_lines_voucher_id",
            table: "fee_voucher_lines",
            column: "voucher_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_vouchers_month_section_id",
            table: "fee_vouchers",
            columns: new[] { "month", "section_id" });

        migrationBuilder.CreateIndex(
            name: "ix_fee_vouchers_school_id",
            table: "fee_vouchers",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_vouchers_school_id_voucher_no",
            table: "fee_vouchers",
            columns: new[] { "school_id", "voucher_no" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_fee_vouchers_section_id",
            table: "fee_vouchers",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_vouchers_session_id",
            table: "fee_vouchers",
            column: "session_id");

        migrationBuilder.CreateIndex(
            name: "ix_fee_vouchers_student_id_month",
            table: "fee_vouchers",
            columns: new[] { "student_id", "month" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_payment_allocations_payment_id",
            table: "payment_allocations",
            column: "payment_id");

        migrationBuilder.CreateIndex(
            name: "ix_payment_allocations_school_id",
            table: "payment_allocations",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_payment_allocations_voucher_line_id",
            table: "payment_allocations",
            column: "voucher_line_id");

        migrationBuilder.CreateIndex(
            name: "ix_payments_date",
            table: "payments",
            column: "date");

        migrationBuilder.CreateIndex(
            name: "ix_payments_school_id",
            table: "payments",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_payments_school_id_receipt_no",
            table: "payments",
            columns: new[] { "school_id", "receipt_no" },
            unique: true,
            filter: "is_deleted = false");

        migrationBuilder.CreateIndex(
            name: "ix_payments_student_id",
            table: "payments",
            column: "student_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_charges_fee_head_id",
            table: "student_charges",
            column: "fee_head_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_charges_school_id",
            table: "student_charges",
            column: "school_id");

        migrationBuilder.CreateIndex(
            name: "ix_student_charges_student_id_month",
            table: "student_charges",
            columns: new[] { "student_id", "month" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "concessions");

        migrationBuilder.DropTable(
            name: "fee_settings");

        migrationBuilder.DropTable(
            name: "fee_structures");

        migrationBuilder.DropTable(
            name: "payment_allocations");

        migrationBuilder.DropTable(
            name: "student_charges");

        migrationBuilder.DropTable(
            name: "fee_voucher_lines");

        migrationBuilder.DropTable(
            name: "payments");

        migrationBuilder.DropTable(
            name: "fee_heads");

        migrationBuilder.DropTable(
            name: "fee_vouchers");
    }
}
