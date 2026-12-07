;;; 6장. 순서 — "할 일들의 순서를 정하지 않으면? 끼어들어야 하는 일은?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/06-ordering.lisp          (마지막 problem)
;;;       scripts/lisp/run.sh docs/dsl-examples/06-ordering.lisp docs/dsl-examples/06-ordering.run.lisp  (세 problem 모두)
;;;
;;; 할 일 목록은 기본이 "적힌 순서대로"(:ordered)다. (:unordered ...)로 묶으면 순서를 플래너가 고른다.
;;; 이번 창고는 packing 문이 닫혀 있다: aisle <-> packing 연결이 없고, !open-packing이 그 연결을 더한다.
;;;   ch06-ordered   상자 옮기기 → 문 열기 순서로 적었다 → 계획 없음
;;;   ch06-unordered 같은 두 일을 :unordered로 → 계획이 나온다. 문 열기가 fetch의 중간
;;;                  (!MOVE R1 DOCK AISLE 다음)에 끼어든다: 묶음 안의 일은 쪼개진 뒤에도
;;;                  서로 순서가 없어서, 다른 일의 subtask 사이에 섞일 수 있다.
;;;   ch06-immediate :immediate 표시한 일은 다른 일보다 먼저 집는다 → !REPORT가 1번
;;; 형식: (:unordered (:task 이름 인자...) ...) — 묶음 안에서는 task마다 :task를 붙인다.

(in-package :shop-user)

(defdomain warehouse-06
  (
   (:operator (!move ?r ?from ?to)
              ((at ?r ?from) (connected ?from ?to))
              ((at ?r ?from))
              ((at ?r ?to)))

   (:operator (!pick-up ?r ?b ?room)
              ((at ?r ?room) (at ?b ?room) (hand-empty ?r))
              ((at ?b ?room) (hand-empty ?r))
              ((holding ?r ?b)))

   (:operator (!drop ?r ?b ?room)
              ((at ?r ?room) (holding ?r ?b))
              ((holding ?r ?b))
              ((at ?b ?room) (hand-empty ?r)))

   (:operator (!open-packing)
              ()
              ()
              ((connected aisle packing) (connected packing aisle)))

   ;; ?_로 시작하는 변수는 "일부러 한 번만 쓴다"는 표시: singleton 경고가 안 나온다.
   (:operator (!report ?_msg)
              ()
              ()
              ())

   ;; (:method 머리  갈래이름 precondition subtask들  갈래이름 precondition subtask들 ...)
   ;; 갈래는 if / else if처럼 동작한다: 위에서부터 precondition을 보고, 처음 맞는 갈래 하나만 쓴다.
   ;; 그 갈래로 쪼갠 길이 나중에 막혀도 다음 갈래로 돌아가지 않는다.
   ;; (돌아가서 다른 선택지를 시도하게 하려면 :method를 따로 정의한다 — 7장)
   (:method (go-to ?r ?to)
            already-there                       ; 이미 거기 있으면 할 일 없음
            ((at ?r ?to))
            ()
            one-step                            ; 바로 이어진 방
            ((at ?r ?from) (connected ?from ?to))
            ((!move ?r ?from ?to))
            via-aisle                           ; aisle을 거쳐서
            ((at ?r ?from) (connected ?from aisle) (connected aisle ?to))
            ((!move ?r ?from aisle) (!move ?r aisle ?to)))

   (:method (fetch ?b ?to)
            ((robot ?r) (at ?b ?from))
            ((go-to ?r ?from)
             (!pick-up ?r ?b ?from)
             (go-to ?r ?to)
             (!drop ?r ?b ?to)))))

(defproblem ch06-ordered warehouse-06
  ((robot r1) (at r1 dock) (hand-empty r1) (at box2 shelf-b)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle))
  ((fetch box2 packing) (!open-packing)))

(defproblem ch06-immediate warehouse-06
  ((robot r1) (at r1 dock) (hand-empty r1) (at box2 shelf-b)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle))
  (:unordered (:task !open-packing)
              (:task fetch box2 packing)
              (:task :immediate !report started)))

(defproblem ch06-unordered warehouse-06
  ((robot r1) (at r1 dock) (hand-empty r1) (at box2 shelf-b)
   (connected dock aisle) (connected aisle dock)
   (connected aisle shelf-a) (connected shelf-a aisle)
   (connected aisle shelf-b) (connected shelf-b aisle))
  (:unordered (:task fetch box2 packing)
              (:task !open-packing)))
